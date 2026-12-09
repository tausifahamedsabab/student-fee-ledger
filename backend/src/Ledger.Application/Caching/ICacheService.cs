namespace Ledger.Application.Caching;

/// <summary>Well-known cache keys for setup list responses.</summary>
public static class CacheKeys
{
    public const string BranchesAll = "branches:all";

    public const string ProgramsAll = "programs:all";
}

/// <summary>
/// Cache abstraction for read-model responses (Redis-backed in
/// Infrastructure). Implementations must never fail the caller: when the
/// backing store is unavailable, reads behave as misses and writes are
/// dropped — PostgreSQL remains the source of truth.
/// </summary>
public interface ICacheService
{
    Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default);

    Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken cancellationToken = default);

    Task RemoveAsync(string key, CancellationToken cancellationToken = default);
}
