using System.Text.Json.Serialization;
using Ledger.Api.Common;
using Ledger.Infrastructure;
using Ledger.Infrastructure.Persistence;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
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

var app = builder.Build();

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
