using System.Security.Cryptography;
using System.Text;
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
/// <remarks>
/// All keys are transparently prefixed with a deterministic namespace
/// (see <see cref="ResolveNamespacePrefix"/>) so application and
/// integration-test environments sharing one Redis instance cannot serve
/// each other's cached rows. Logical keys, TTL, and payload format are
/// unchanged within a namespace.
/// </remarks>
public sealed class RedisCacheService(
    IConnectionMultiplexer multiplexer,
    TimeSpan defaultTtl,
    string namespacePrefix = "") : ICacheService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private string KeyPrefix { get; } = NormalizePrefix(namespacePrefix);

    private string Namespaced(string key) => KeyPrefix + key;

    /// <summary>
    /// Resolves the cache key prefix: an explicit configured namespace
    /// (<c>Cache:Namespace</c>) wins; otherwise a deterministic
    /// <c>db&lt;hash&gt;:</c> prefix derived from the PostgreSQL connection
    /// string (same database → same prefix, different databases → different
    /// prefixes, stable across restarts); otherwise <c>default:</c>.
    /// </summary>
    public static string ResolveNamespacePrefix(string? configuredNamespace, string? postgresConnectionString)
    {
        var configured = configuredNamespace?.Trim() ?? string.Empty;
        if (configured.Length > 0)
        {
            var sanitized = new string(configured.Select(ch =>
                char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '-').ToArray());
            return sanitized + ":";
        }

        var connection = postgresConnectionString?.Trim() ?? string.Empty;
        if (connection.Length > 0)
        {
            var hash = Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(connection.ToLowerInvariant())))[..8].ToLowerInvariant();
            return $"db{hash}:";
        }

        return "default:";
    }

    private static string NormalizePrefix(string? prefix)
    {
        var value = prefix?.Trim() ?? string.Empty;
        return value.Length == 0 || value.EndsWith(':') ? value : value + ":";
    }

    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        if (!multiplexer.IsConnected)
        {
            return default;
        }

        try
        {
            var value = await multiplexer.GetDatabase().StringGetAsync(Namespaced(key));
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
                    await multiplexer.GetDatabase().KeyDeleteAsync(Namespaced(key));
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
            await multiplexer.GetDatabase().StringSetAsync(Namespaced(key), payload, ttl ?? defaultTtl);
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
            await multiplexer.GetDatabase().KeyDeleteAsync(Namespaced(key));
        }
        catch (Exception ex) when (ex is RedisConnectionException or RedisTimeoutException or RedisServerException)
        {
            // Cache failures must never fail the API request.
        }
    }
}
