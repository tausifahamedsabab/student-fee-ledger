using Ledger.Infrastructure.Persistence;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Ledger.Api.Common;

/// <summary>
/// Readiness check: verifies PostgreSQL connectivity through the
/// application's DbContext. When no connection string is configured the
/// DbContext is not registered and readiness correctly reports Unhealthy
/// (in production the connection string always comes from the environment).
/// </summary>
public sealed class DatabaseHealthCheck(IServiceProvider services) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var dbContext = services.GetService<LedgerDbContext>();
        if (dbContext is null)
        {
            return HealthCheckResult.Unhealthy("Database is not configured (no connection string).");
        }

        try
        {
            var canConnect = await dbContext.Database.CanConnectAsync(cancellationToken);
            return canConnect
                ? HealthCheckResult.Healthy("Database is reachable.")
                : HealthCheckResult.Unhealthy("Database connection failed.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Database connection failed.", ex);
        }
    }
}
