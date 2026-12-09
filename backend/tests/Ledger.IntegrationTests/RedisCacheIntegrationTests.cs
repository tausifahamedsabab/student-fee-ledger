using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ledger.Api.Contracts;
using Ledger.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using StackExchange.Redis;

namespace Ledger.IntegrationTests;

/// <summary>
/// Redis list-cache behavior for GET /branches and GET /programs against
/// the real API + PostgreSQL. No-ops unless both
/// LEDGER_TEST_CONNECTION_STRING and LEDGER_TEST_REDIS_CONNECTION_STRING
/// are set (the unreachable-Redis fallback test needs only the former).
/// </summary>
[Trait("Category", "LivePostgreSQL")]
public class RedisCacheIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private sealed class CacheFactory(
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

    private static string? GetPostgresConnectionStringOrNull()
    {
        var connectionString = Environment.GetEnvironmentVariable("LEDGER_TEST_CONNECTION_STRING");
        return string.IsNullOrWhiteSpace(connectionString) ? null : connectionString;
    }

    private static string? GetRedisConnectionStringOrNull()
    {
        var connectionString = Environment.GetEnvironmentVariable("LEDGER_TEST_REDIS_CONNECTION_STRING");
        return string.IsNullOrWhiteSpace(connectionString) ? null : connectionString;
    }

    private static async Task MigrateAsync(string connectionString)
    {
        await using var context = new LedgerDbContext(
            new DbContextOptionsBuilder<LedgerDbContext>().UseNpgsql(connectionString).Options);
        await context.Database.MigrateAsync();
    }

    private static string RandomNumericCode()
        => (Math.Abs(Guid.NewGuid().GetHashCode()) % 1000).ToString("D3");

    private static async Task<BranchResponse> CreateBranchAsync(HttpClient client)
    {
        for (var attempt = 0; attempt < 25; attempt++)
        {
            var code = RandomNumericCode();
            var response = await client.PostAsJsonAsync(
                "/api/branches",
                new CreateBranchRequest("Cache Branch " + code, code),
                JsonOptions);
            if (response.StatusCode == HttpStatusCode.Created)
            {
                return (await response.Content.ReadFromJsonAsync<BranchResponse>(JsonOptions))!;
            }
        }

        throw new InvalidOperationException("Could not allocate a unique numeric branch code.");
    }

    [Fact]
    public async Task BranchesCache_PrimesOnGet_InvalidatesOnCreate()
    {
        var postgres = GetPostgresConnectionStringOrNull();
        var redis = GetRedisConnectionStringOrNull();
        if (postgres is null || redis is null) return;
        await MigrateAsync(postgres);

        using var factory = new CacheFactory(postgres, redis);
        using var client = factory.CreateClient();
        await using var multiplexer = await ConnectionMultiplexer.ConnectAsync(redis);
        var db = multiplexer.GetDatabase();

        var firstGet = await client.GetAsync("/api/branches?pageSize=100");
        Assert.Equal(HttpStatusCode.OK, firstGet.StatusCode);
        Assert.True((await db.StringGetAsync("branches:all")).HasValue, "branches:all should be cached after GET");

        var created = await CreateBranchAsync(client);
        Assert.False((await db.StringGetAsync("branches:all")).HasValue, "branches:all must be invalidated after create");

        var secondGet = await client.GetFromJsonAsync<PagedResponse<BranchResponse>>(
            "/api/branches?pageSize=100", JsonOptions);
        Assert.Contains(secondGet!.Items, b => b.Id == created.Id);
        Assert.True((await db.StringGetAsync("branches:all")).HasValue, "branches:all should be re-cached after GET");
    }

    [Fact]
    public async Task ProgramsCache_InvalidatesOnProgramCreateAndCourseFeePatch()
    {
        var postgres = GetPostgresConnectionStringOrNull();
        var redis = GetRedisConnectionStringOrNull();
        if (postgres is null || redis is null) return;
        await MigrateAsync(postgres);

        using var factory = new CacheFactory(postgres, redis);
        using var client = factory.CreateClient();
        await using var multiplexer = await ConnectionMultiplexer.ConnectAsync(redis);
        var db = multiplexer.GetDatabase();

        var prime = await client.GetAsync("/api/programs?pageSize=100");
        Assert.Equal(HttpStatusCode.OK, prime.StatusCode);
        Assert.True((await db.StringGetAsync("programs:all")).HasValue);

        var createResponse = await client.PostAsJsonAsync(
            "/api/programs",
            new CreateProgramRequest("Cache Program " + Guid.NewGuid().ToString("N")[..6], [
                new CreateProgramCourseRequest("Cache Course", 1234L),
            ]),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var program = (await createResponse.Content.ReadFromJsonAsync<ProgramResponse>(JsonOptions))!;
        Assert.False((await db.StringGetAsync("programs:all")).HasValue, "programs:all must be invalidated after program create");

        await client.GetAsync("/api/programs?pageSize=100");
        Assert.True((await db.StringGetAsync("programs:all")).HasValue);

        var course = Assert.Single(program.Courses);
        var patch = await client.PatchAsJsonAsync(
            $"/api/courses/{course.Id}", new UpdateCourseFeeRequest(4321L), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, patch.StatusCode);
        Assert.False((await db.StringGetAsync("programs:all")).HasValue, "programs:all must be invalidated after fee patch");

        var list = await client.GetFromJsonAsync<PagedResponse<ProgramResponse>>(
            "/api/programs?pageSize=100", JsonOptions);
        var found = Assert.Single(list!.Items, p => p.Id == program.Id);
        Assert.Equal(4321L, Assert.Single(found.Courses).FeeAmount);
    }

    [Fact]
    public async Task BranchesCache_CorruptedEntry_FallsBackToPostgreSQL_AndRecaches()
    {
        var postgres = GetPostgresConnectionStringOrNull();
        var redis = GetRedisConnectionStringOrNull();
        if (postgres is null || redis is null) return;
        await MigrateAsync(postgres);

        using var factory = new CacheFactory(postgres, redis);
        using var client = factory.CreateClient();
        await using var multiplexer = await ConnectionMultiplexer.ConnectAsync(redis);
        var db = multiplexer.GetDatabase();

        var created = await CreateBranchAsync(client);

        // Poison the cache entry with malformed JSON (simulates corruption
        // or a payload written by an incompatible DTO shape).
        await db.StringSetAsync("branches:all", "{ this is not valid json");

        var list = await client.GetFromJsonAsync<PagedResponse<BranchResponse>>(
            "/api/branches?pageSize=100", JsonOptions);
        Assert.NotNull(list);
        Assert.Contains(list!.Items, b => b.Id == created.Id);

        // The corrupt entry was treated as a miss and replaced with a valid
        // payload by the normal cache-aside write.
        var recached = await db.StringGetAsync("branches:all");
        Assert.True(recached.HasValue, "branches:all should be re-cached after fallback");
        using var parsed = JsonDocument.Parse(recached.ToString());
        Assert.Equal(JsonValueKind.Array, parsed.RootElement.ValueKind);
    }

    [Fact]
    public async Task ProgramsCache_CorruptedEntry_FallsBackToPostgreSQL_AndRecaches()
    {
        var postgres = GetPostgresConnectionStringOrNull();
        var redis = GetRedisConnectionStringOrNull();
        if (postgres is null || redis is null) return;
        await MigrateAsync(postgres);

        using var factory = new CacheFactory(postgres, redis);
        using var client = factory.CreateClient();
        await using var multiplexer = await ConnectionMultiplexer.ConnectAsync(redis);
        var db = multiplexer.GetDatabase();

        var createResponse = await client.PostAsJsonAsync(
            "/api/programs",
            new CreateProgramRequest("Cache Program " + Guid.NewGuid().ToString("N")[..6], [
                new CreateProgramCourseRequest("Cache Course", 1234L),
            ]),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var program = (await createResponse.Content.ReadFromJsonAsync<ProgramResponse>(JsonOptions))!;

        await db.StringSetAsync("programs:all", "{ this is not valid json");

        var list = await client.GetFromJsonAsync<PagedResponse<ProgramResponse>>(
            "/api/programs?pageSize=100", JsonOptions);
        Assert.NotNull(list);
        Assert.Contains(list!.Items, p => p.Id == program.Id);

        var recached = await db.StringGetAsync("programs:all");
        Assert.True(recached.HasValue, "programs:all should be re-cached after fallback");
        using var parsed = JsonDocument.Parse(recached.ToString());
        Assert.Equal(JsonValueKind.Array, parsed.RootElement.ValueKind);
    }
    [Fact]
    public async Task RedisUnavailable_GetEndpointsStillServeFromPostgreSQL()
    {
        var postgres = GetPostgresConnectionStringOrNull();
        if (postgres is null) return;
        await MigrateAsync(postgres);

        using var factory = new CacheFactory(postgres, "localhost:6399,abortConnect=false");
        using var client = factory.CreateClient();

        var branches = await client.GetAsync("/api/branches?pageSize=100");
        Assert.Equal(HttpStatusCode.OK, branches.StatusCode);

        var programs = await client.GetAsync("/api/programs?pageSize=100");
        Assert.Equal(HttpStatusCode.OK, programs.StatusCode);
    }
}
