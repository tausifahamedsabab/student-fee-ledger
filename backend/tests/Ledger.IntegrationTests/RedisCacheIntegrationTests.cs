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
using Npgsql;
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
        string? redisConnectionString,
        string cacheNamespace = "integration-tests") : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:Postgres", postgresConnectionString);
            // Explicit deterministic namespace: integration tests must never
            // read or pollute the application's cache entries when both share
            // one Redis instance (see F1 / DECISIONS §39).
            builder.UseSetting("Cache:Namespace", cacheNamespace);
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
        Assert.True((await db.StringGetAsync("integration-tests:branches:all")).HasValue, "branches:all should be cached after GET");

        var created = await CreateBranchAsync(client);
        Assert.False((await db.StringGetAsync("integration-tests:branches:all")).HasValue, "branches:all must be invalidated after create");

        var secondGet = await client.GetFromJsonAsync<PagedResponse<BranchResponse>>(
            "/api/branches?pageSize=100", JsonOptions);
        Assert.Contains(secondGet!.Items, b => b.Id == created.Id);
        Assert.True((await db.StringGetAsync("integration-tests:branches:all")).HasValue, "branches:all should be re-cached after GET");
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
        Assert.True((await db.StringGetAsync("integration-tests:programs:all")).HasValue);

        var createResponse = await client.PostAsJsonAsync(
            "/api/programs",
            new CreateProgramRequest("Cache Program " + Guid.NewGuid().ToString("N")[..6], [
                new CreateProgramCourseRequest("Cache Course", 1234L),
            ]),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var program = (await createResponse.Content.ReadFromJsonAsync<ProgramResponse>(JsonOptions))!;
        Assert.False((await db.StringGetAsync("integration-tests:programs:all")).HasValue, "programs:all must be invalidated after program create");

        await client.GetAsync("/api/programs?pageSize=100");
        Assert.True((await db.StringGetAsync("integration-tests:programs:all")).HasValue);

        var course = Assert.Single(program.Courses);
        var patch = await client.PatchAsJsonAsync(
            $"/api/courses/{course.Id}", new UpdateCourseFeeRequest(4321L), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, patch.StatusCode);
        Assert.False((await db.StringGetAsync("integration-tests:programs:all")).HasValue, "programs:all must be invalidated after fee patch");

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
        await db.StringSetAsync("integration-tests:branches:all", "{ this is not valid json");

        var list = await client.GetFromJsonAsync<PagedResponse<BranchResponse>>(
            "/api/branches?pageSize=100", JsonOptions);
        Assert.NotNull(list);
        Assert.Contains(list!.Items, b => b.Id == created.Id);

        // The corrupt entry was treated as a miss and replaced with a valid
        // payload by the normal cache-aside write.
        var recached = await db.StringGetAsync("integration-tests:branches:all");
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

        await db.StringSetAsync("integration-tests:programs:all", "{ this is not valid json");

        var list = await client.GetFromJsonAsync<PagedResponse<ProgramResponse>>(
            "/api/programs?pageSize=100", JsonOptions);
        Assert.NotNull(list);
        Assert.Contains(list!.Items, p => p.Id == program.Id);

        var recached = await db.StringGetAsync("integration-tests:programs:all");
        Assert.True(recached.HasValue, "programs:all should be re-cached after fallback");
        using var parsed = JsonDocument.Parse(recached.ToString());
        Assert.Equal(JsonValueKind.Array, parsed.RootElement.ValueKind);
    }
    [Fact]
    public async Task CacheNamespace_TwoDatabasesSharingOneRedis_CannotReadEachOthersEntries()
    {
        var postgres = GetPostgresConnectionStringOrNull();
        var redis = GetRedisConnectionStringOrNull();
        if (postgres is null || redis is null) return;
        await MigrateAsync(postgres);

        const string secondDatabase = "student_fee_ledger_cache_b";
        var secondConnection = await CreateSecondDatabaseAsync(postgres, secondDatabase);
        try
        {
            await MigrateAsync(secondConnection);

            using var factoryA = new CacheFactory(postgres, redis, "test-isolation-a");
            using var factoryB = new CacheFactory(secondConnection, redis, "test-isolation-b");
            using var clientA = factoryA.CreateClient();
            using var clientB = factoryB.CreateClient();
            await using var multiplexer = await ConnectionMultiplexer.ConnectAsync(redis);
            var db = multiplexer.GetDatabase();

            // Seed + prime namespace A from database A.
            var branchA = await CreateBranchAsync(clientA);
            var listA = await clientA.GetFromJsonAsync<PagedResponse<BranchResponse>>(
                "/api/branches?pageSize=100", JsonOptions);
            Assert.Contains(listA!.Items, b => b.Id == branchA.Id);
            Assert.True((await db.StringGetAsync("test-isolation-a:branches:all")).HasValue);

            // Namespace B (database B) must not see A's cached branch.
            var listB = await clientB.GetFromJsonAsync<PagedResponse<BranchResponse>>(
                "/api/branches?pageSize=100", JsonOptions);
            Assert.DoesNotContain(listB!.Items, b => b.Id == branchA.Id);
            Assert.True((await db.StringGetAsync("test-isolation-b:branches:all")).HasValue);

            // Seed B and verify both directions stay isolated.
            var branchB = await CreateBranchAsync(clientB);
            var listB2 = await clientB.GetFromJsonAsync<PagedResponse<BranchResponse>>(
                "/api/branches?pageSize=100", JsonOptions);
            Assert.Contains(listB2!.Items, b => b.Id == branchB.Id);
            Assert.DoesNotContain(listB2.Items, b => b.Id == branchA.Id);

            var listA2 = await clientA.GetFromJsonAsync<PagedResponse<BranchResponse>>(
                "/api/branches?pageSize=100", JsonOptions);
            Assert.Contains(listA2!.Items, b => b.Id == branchA.Id);
            Assert.DoesNotContain(listA2.Items, b => b.Id == branchB.Id);
        }
        finally
        {
            await using var multiplexer = await ConnectionMultiplexer.ConnectAsync(redis);
            var db = multiplexer.GetDatabase();
            await db.KeyDeleteAsync("test-isolation-a:branches:all");
            await db.KeyDeleteAsync("test-isolation-b:branches:all");
            await DropDatabaseAsync(postgres, secondDatabase);
        }
    }

    private static async Task<string> CreateSecondDatabaseAsync(string baseConnectionString, string databaseName)
    {
        var builder = new NpgsqlConnectionStringBuilder(baseConnectionString) { Database = "postgres" };
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)", connection);
        await command.ExecuteNonQueryAsync();
        await using var create = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", connection);
        await create.ExecuteNonQueryAsync();
        builder.Database = databaseName;
        return builder.ConnectionString;
    }

    private static async Task DropDatabaseAsync(string baseConnectionString, string databaseName)
    {
        var builder = new NpgsqlConnectionStringBuilder(baseConnectionString) { Database = "postgres" };
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)", connection);
        await command.ExecuteNonQueryAsync();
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
