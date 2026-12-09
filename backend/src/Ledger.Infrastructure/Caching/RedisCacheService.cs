using System.Text.Json;
using Ledger.Application.Caching;
using StackExchange.Redis;

namespace Ledger.Infrastructure.Caching;

/// <summary>
/// Redis-backed <see cref="ICacheService"/>. Any Redis failure (including
/// "not connected") degrades silently to a cache miss / dropped write so
/// API requests always fall back to PostgreSQL. A cached entry whose JSON
/// cannot be deserialized (corrupted or written by an older DTO shape) is
/// treated as a cache miss and evicted best-effort. JSON serialization is
/// used for the cached DTO payloads.
/// </summary>
public sealed class RedisCacheService(IConnectionMultiplexer multiplexer, TimeSpan defaultTtl) : ICacheService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        if (!multiplexer.IsConnected)
        {
            return default;
        }

        try
        {
            var value = await multiplexer.GetDatabase().StringGetAsync(key);
            if (!value.HasValue)
            {
                return default;
            }

            return JsonSerializer.Deserialize<T>(value.ToString(), JsonOptions);
        }
        catch (JsonException)
        {
            // Malformed or outdated cached payload: never let a corrupt
            // entry fail the request. Evict it best-effort (a Redis outage
            // during eviction must not mask the miss), then fall back to
            // the database via the caller.
            try
            {
                if (multiplexer.IsConnected)
                {
                    await multiplexer.GetDatabase().KeyDeleteAsync(key);
                }
            }
            catch (Exception ex) when (ex is RedisConnectionException or RedisTimeoutException or RedisServerException)
            {
                // Eviction is best-effort only.
            }

            return default;
        }
        catch (Exception ex) when (ex is RedisConnectionException or RedisTimeoutException or RedisServerException)
        {
            return default;
        }
    }

    public async Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken cancellationToken = default)
    {
        if (!multiplexer.IsConnected)
        {
            return;
        }

        try
        {
            var payload = JsonSerializer.Serialize(value, JsonOptions);
            await multiplexer.GetDatabase().StringSetAsync(key, payload, ttl ?? defaultTtl);
        }
        catch (Exception ex) when (ex is RedisConnectionException or RedisTimeoutException or RedisServerException)
        {
            // Cache failures must never fail the API request.
        }
    }

    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        if (!multiplexer.IsConnected)
        {
            return;
        }

        try
        {
            await multiplexer.GetDatabase().KeyDeleteAsync(key);
        }
        catch (Exception ex) when (ex is RedisConnectionException or RedisTimeoutException or RedisServerException)
        {
            // Cache failures must never fail the API request.
        }
    }
}
