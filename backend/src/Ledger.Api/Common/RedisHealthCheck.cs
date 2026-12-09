using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace Ledger.Api.Common;

/// <summary>
/// Readiness check for Redis (cache only — never used for financial
/// correctness). When Redis is not configured the check reports Healthy
/// with a description, mirroring the optional registration in
/// Infrastructure's DependencyInjection.
/// </summary>
public sealed class RedisHealthCheck(IServiceProvider services) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var multiplexer = services.GetService<IConnectionMultiplexer>();
        if (multiplexer is null)
        {
            return HealthCheckResult.Healthy("Redis is not configured (cache disabled).");
        }

        try
        {
            await multiplexer.GetDatabase().PingAsync(CommandFlags.None);
            return HealthCheckResult.Healthy("Redis is reachable.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Redis connection failed.", ex);
        }
    }
}
