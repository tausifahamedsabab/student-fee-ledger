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
// RFC 7807 ProblemDetails for all unhandled/application errors.
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
// CORS for the browser frontend. Precedence: CORS_ALLOWED_ORIGINS
// environment variable (comma-separated, e.g. your Vercel origin in
// production) > "Cors:AllowedOrigins" configuration > local Vite defaults.
var corsOriginsFromEnv = Environment.GetEnvironmentVariable("CORS_ALLOWED_ORIGINS");
var corsOrigins = !string.IsNullOrWhiteSpace(corsOriginsFromEnv)
    ? corsOriginsFromEnv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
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
