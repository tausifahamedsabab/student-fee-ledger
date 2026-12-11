using System.Net;
using System.Text.Json.Serialization;
using Ledger.Api.Common;
using Ledger.Infrastructure;
using Ledger.Infrastructure.Persistence;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddControllers();
// Enum values (e.g. PaymentMethod) are exchanged as names ("Cash"), not numbers.
builder.Services.Configure<JsonOptions>(options =>
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
// Swagger (OpenAPI + UI) for Development. The built-in OpenAPI document
// above is preserved; Swagger UI is not exposed in Production.
builder.Services.AddSwaggerGen();
// RFC 7807 ProblemDetails for all unhandled/application errors.
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
// CORS for the browser frontend. Precedence: Cors__AllowedOrigins
// environment variable (comma-separated, trimmed) > CORS_ALLOWED_ORIGINS
// (existing deployments) > "Cors:AllowedOrigins" configuration section >
// local Vite defaults (which always include http://localhost:5173).
string[] SplitOrigins(string? value) => string.IsNullOrWhiteSpace(value)
    ? []
    : value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

var corsOriginsFromKey = SplitOrigins(builder.Configuration["Cors:AllowedOrigins"]);
var corsOriginsFromEnv = SplitOrigins(Environment.GetEnvironmentVariable("CORS_ALLOWED_ORIGINS"));
var corsOrigins = corsOriginsFromKey.Length > 0
    ? corsOriginsFromKey
    : corsOriginsFromEnv.Length > 0
        ? corsOriginsFromEnv
        : builder.Configuration
            .GetSection("Cors:AllowedOrigins")
            .Get<string[]>()
            ?? ["http://localhost:5173", "http://localhost:4173"];

// Production must never silently fall back to the development localhost
// CORS defaults shipped in appsettings.json: an explicit origin from
// Cors__AllowedOrigins or CORS_ALLOWED_ORIGINS is required.
if (builder.Environment.IsProduction()
    && corsOriginsFromKey.Length == 0
    && corsOriginsFromEnv.Length == 0)
{
    throw new InvalidOperationException(
        "Production CORS origins are not configured. Set CORS_ALLOWED_ORIGINS (or Cors__AllowedOrigins) " +
        "to the deployed frontend origin(s); refusing to fall back to development localhost defaults.");
}

builder.Services.AddCors(options =>
    options.AddDefaultPolicy(policy => policy
        .WithOrigins(corsOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()));
// Health checks: "live" = process up (no dependencies), "ready" =
// dependencies reachable (PostgreSQL + Redis). See /health/live and
// /health/ready endpoint mappings below.
builder.Services.AddHealthChecks()
    .AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["live"])
    .AddCheck<DatabaseHealthCheck>("database", failureStatus: HealthStatus.Unhealthy, tags: ["ready"])
    .AddCheck<RedisHealthCheck>("redis", failureStatus: HealthStatus.Unhealthy, tags: ["ready"]);

// Optional forwarded-headers support for a TLS-terminating reverse
// proxy. Disabled unless Deployment:TrustedProxyIps lists the proxy IPs
// explicitly (comma-separated, env: Deployment__TrustedProxyIps) —
// X-Forwarded-* headers from untrusted sources are never honored.
var trustedProxyIps = SplitOrigins(builder.Configuration["Deployment:TrustedProxyIps"]);
var trustForwardedHeaders = trustedProxyIps.Length > 0;
if (trustForwardedHeaders)
{
    var proxies = trustedProxyIps
        .Select(value => IPAddress.TryParse(value, out var ip)
            ? ip
            : throw new InvalidOperationException($"Deployment:TrustedProxyIps entry '{value}' is not a valid IP address."))
        .ToList();
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (var proxy in proxies)
        {
            options.KnownProxies.Add(proxy);
        }
    });
}

var app = builder.Build();

if (trustForwardedHeaders)
{
    app.UseForwardedHeaders();
}

app.UseExceptionHandler();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI(options =>
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Student Fee Ledger API"));
}

app.UseHttpsRedirection();

app.UseCors();

app.UseAuthorization();

app.MapControllers();

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("live"),
});
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
});
// Plain /health reports readiness (database + Redis), for platforms and
// tooling that probe a single conventional endpoint.
app.MapHealthChecks("/health", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
});

// Friendly root response: visiting "/" shows API status instead of 404. The
// documentation link is included only when Swagger UI is enabled
// (Development, matching the pipeline block above).
app.MapGet("/", () =>
{
    var response = new Dictionary<string, object>
    {
        ["name"] = "Student Fee & Due Ledger API",
        ["status"] = "running",
        ["message"] = "Backend API is running successfully.",
        ["health"] = "/health",
    };
    if (app.Environment.IsDevelopment())
    {
        response["documentation"] = "/swagger";
    }

    return Results.Ok(response);
});

// Optional startup migrations (deployment-time only; default off).
// Set Database__AutoMigrate=true in the environment (the production
// Compose file does) to apply EF migrations before serving traffic.
// EF Core serializes concurrent migrators with a PostgreSQL advisory
// lock, so this is safe with multiple instances starting together.
if (builder.Configuration.GetValue<bool>("Database:AutoMigrate"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var dbContext = scope.ServiceProvider.GetService<LedgerDbContext>();
    if (dbContext is not null)
    {
        await dbContext.Database.MigrateAsync();
    }
}

app.Run();

// Exposed for WebApplicationFactory<Program> in integration tests.
public partial class Program
{
}
