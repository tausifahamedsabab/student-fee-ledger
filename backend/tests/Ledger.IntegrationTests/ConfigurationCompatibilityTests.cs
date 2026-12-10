using System.Net;
using Ledger.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace Ledger.IntegrationTests;

/// <summary>
/// B1 configuration-compatibility checks against live PostgreSQL:
/// the preferred connection-string keys (`ConnectionStrings__Postgres`,
/// `Redis__ConnectionString`) must be honored without the legacy fallback
/// keys being present. No-ops unless LEDGER_TEST_CONNECTION_STRING is set;
/// the correct-Redis case additionally needs LEDGER_TEST_REDIS_CONNECTION_STRING.
/// </summary>
[Trait("Category", "LivePostgreSQL")]
public class ConfigurationCompatibilityTests
{
    private sealed class AliasFactory(
        string postgresConnectionString,
        string? redisConnectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:Postgres", postgresConnectionString);
            if (redisConnectionString is not null)
            {
                builder.UseSetting("Redis:ConnectionString", redisConnectionString);
            }
        }
    }

    private sealed class ProductionFactory(string? postgresConnectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            if (postgresConnectionString is not null)
            {
                builder.UseSetting("ConnectionStrings:Postgres", postgresConnectionString);
            }
        }
    }
    private static string? GetPostgresConnectionStringOrNull()
    {
        var connectionString = Environment.GetEnvironmentVariable("LEDGER_TEST_CONNECTION_STRING");
        return string.IsNullOrWhiteSpace(connectionString) ? null : connectionString;
    }

    private async Task MigrateAsync(string connectionString)
    {
        await using var context = new LedgerDbContext(
            new DbContextOptionsBuilder<LedgerDbContext>().UseNpgsql(connectionString).Options);
        await context.Database.MigrateAsync();
    }

    /// <summary>
    /// Runs <paramref name="action"/> with the legacy DefaultConnection env
    /// var removed (other factories in this assembly set it process-wide),
    /// restoring it afterwards so the alias factories prove the new keys.
    /// </summary>
    private static async Task WithDefaultConnectionRemovedAsync(Func<Task> action)
    {
        var previous = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", null);
        try
        {
            await action();
        }
        finally
        {
            Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", previous);
        }
    }

    [Fact]
    public async Task PostgresAlias_Only_ReadyAndPlainHealthAreHealthy()
    {
        var connectionString = GetPostgresConnectionStringOrNull();
        if (connectionString is null) return;
        await MigrateAsync(connectionString);

        await WithDefaultConnectionRemovedAsync(async () =>
        {
            using var factory = new AliasFactory(connectionString, redisConnectionString: null);
            using var client = factory.CreateClient();

            var ready = await client.GetAsync("/health/ready");
            Assert.Equal(HttpStatusCode.OK, ready.StatusCode);

            var plain = await client.GetAsync("/health");
            Assert.Equal(HttpStatusCode.OK, plain.StatusCode);
            Assert.Contains("Healthy", await plain.Content.ReadAsStringAsync());

            var live = await client.GetAsync("/health/live");
            Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        });
    }

    [Fact]
    public async Task RedisAlias_UnreachableRedis_MakesReadyUnhealthy_ProvingKeyIsRead()
    {
        var connectionString = GetPostgresConnectionStringOrNull();
        if (connectionString is null) return;
        await MigrateAsync(connectionString);

        await WithDefaultConnectionRemovedAsync(async () =>
        {
            using var factory = new AliasFactory(
                connectionString,
                // Nothing listens on 6399: readiness must fail on the Redis
                // check, which can only happen if the alias key was consumed
                // (without it, Redis is "not configured" and reports Healthy).
                redisConnectionString: "localhost:6399,abortConnect=false");
            using var client = factory.CreateClient();

            var ready = await client.GetAsync("/health/ready");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);

            // Liveness stays healthy regardless of dependencies.
            var live = await client.GetAsync("/health/live");
            Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        });
    }

    [Fact]
    public async Task RedisAlias_ReachableRedis_ReadyIsHealthy()
    {
        var connectionString = GetPostgresConnectionStringOrNull();
        var redisConnectionString = Environment.GetEnvironmentVariable("LEDGER_TEST_REDIS_CONNECTION_STRING");
        if (connectionString is null || string.IsNullOrWhiteSpace(redisConnectionString))
        {
            // Optional locally (dev Compose Redis); set the env var to run.
            return;
        }
        await MigrateAsync(connectionString);

        await WithDefaultConnectionRemovedAsync(async () =>
        {
            using var factory = new AliasFactory(connectionString, redisConnectionString);
            using var client = factory.CreateClient();

            var ready = await client.GetAsync("/health/ready");
            Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        });
    }
    private static async Task WithCorsEnvRemovedAsync(Func<Task> action)
    {
        var previousCors = Environment.GetEnvironmentVariable("CORS_ALLOWED_ORIGINS");
        var previousCorsKey = Environment.GetEnvironmentVariable("Cors__AllowedOrigins");
        Environment.SetEnvironmentVariable("CORS_ALLOWED_ORIGINS", null);
        Environment.SetEnvironmentVariable("Cors__AllowedOrigins", null);
        try
        {
            await action();
        }
        finally
        {
            Environment.SetEnvironmentVariable("CORS_ALLOWED_ORIGINS", previousCors);
            Environment.SetEnvironmentVariable("Cors__AllowedOrigins", previousCorsKey);
        }
    }

    [Fact]
    public async Task Production_WithoutCorsEnv_FailsFastInsteadOfLocalhostFallback()
    {
        await WithCorsEnvRemovedAsync(async () =>
        {
            await Task.Yield();
            using var factory = new ProductionFactory(GetPostgresConnectionStringOrNull());
            var ex = Record.Exception(() =>
            {
                using var client = factory.CreateClient();
            });
            Assert.NotNull(ex);
            Assert.Contains("CORS_ALLOWED_ORIGINS", ex!.ToString());
        });
    }

    [Fact]
    public async Task Production_WithCorsEnv_StartsAndServesLiveness()
    {
        var previousCors = Environment.GetEnvironmentVariable("CORS_ALLOWED_ORIGINS");
        Environment.SetEnvironmentVariable("CORS_ALLOWED_ORIGINS", "https://example.vercel.app");
        try
        {
            using var factory = new ProductionFactory(GetPostgresConnectionStringOrNull());
            using var client = factory.CreateClient();
            var live = await client.GetAsync("/health/live");
            Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        }
        finally
        {
            Environment.SetEnvironmentVariable("CORS_ALLOWED_ORIGINS", previousCors);
        }
    }
}