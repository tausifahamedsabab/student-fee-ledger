using Ledger.Application.Branches;
using Ledger.Application.Caching;
using Ledger.Application.Common.Exceptions;
using Ledger.Application.Common.Interfaces;
using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Entities;

namespace Ledger.UnitTests.Application;

public class BranchServiceTests
{
    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveChangesCallCount { get; private set; }
        public bool TransactionCommitted { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveChangesCallCount++;
            return Task.FromResult(1);
        }

        public async Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default)
        {
            var result = await action(cancellationToken);
            TransactionCommitted = true;
            return result;
        }
    }

    private sealed class FakeBranchRepository : IBranchRepository
    {
        public Dictionary<Guid, Branch> Branches { get; } = new();
        public int ListCallCount { get; private set; }

        public Task<Branch?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Branches.TryGetValue(id, out var branch) ? branch : null);

        public Task AddAsync(Branch branch, CancellationToken cancellationToken = default)
        {
            Branches[branch.Id] = branch;
            return Task.CompletedTask;
        }

        public Task<(IReadOnlyList<Branch> Items, int TotalCount)> ListAsync(
            int skip, int take, CancellationToken cancellationToken = default)
        {
            ListCallCount++;
            return Task.FromResult<(IReadOnlyList<Branch>, int)>((
                Branches.Values.ToList(), Branches.Count));
        }
    }

    private sealed class FakeCounterRepository : IBranchReceiptCounterRepository
    {
        public List<BranchReceiptCounter> Counters { get; } = new();

        public Task<BranchReceiptCounter?> GetByBranchIdAsync(Guid branchId, CancellationToken cancellationToken = default)
            => Task.FromResult(Counters.FirstOrDefault(c => c.BranchId == branchId));

        public Task AddAsync(BranchReceiptCounter counter, CancellationToken cancellationToken = default)
        {
            Counters.Add(counter);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeCacheService : ICacheService
    {
        public Dictionary<string, object?> Store { get; } = new();
        public List<string> RemovedKeys { get; } = new();
        public int SetCount { get; private set; }

        public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
            => Task.FromResult(Store.TryGetValue(key, out var value) ? (T?)value : default);

        public Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken cancellationToken = default)
        {
            Store[key] = value;
            SetCount++;
            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
        {
            RemovedKeys.Add(key);
            Store.Remove(key);
            return Task.CompletedTask;
        }
    }

    private sealed class Fixture
    {
        public FakeBranchRepository Branches { get; } = new();
        public FakeCounterRepository Counters { get; } = new();
        public FakeUnitOfWork UnitOfWork { get; } = new();
        public FakeCacheService Cache { get; } = new();
        public BranchService Service { get; }

        public Fixture()
        {
            Service = new BranchService(Branches, Counters, UnitOfWork, new CreateBranchRequestValidator(), Cache);
        }
    }

    [Fact]
    public async Task Create_ValidNumericCode_CreatesBranchAndCounter_AndInvalidatesCache()
    {
        var fixture = new Fixture();

        var branch = await fixture.Service.CreateAsync(new CreateBranchRequest(" Dhaka Main ", "123"));

        Assert.Equal("Dhaka Main", branch.Name);
        Assert.Equal("123", branch.Code);
        Assert.True(fixture.UnitOfWork.TransactionCommitted);
        Assert.Equal(1, fixture.UnitOfWork.SaveChangesCallCount);
        Assert.Single(fixture.Counters.Counters);
        Assert.Equal(branch.Id, fixture.Counters.Counters[0].BranchId);
        Assert.Equal(0L, fixture.Counters.Counters[0].LastNumber);
        Assert.Contains(CacheKeys.BranchesAll, fixture.Cache.RemovedKeys);
    }

    [Theory]
    [InlineData("12")]     // too short
    [InlineData("1234")]   // too long
    [InlineData("12A")]    // letter
    [InlineData("ABC")]    // letters
    [InlineData("1 3")]    // inner space
    [InlineData("")]       // empty
    public async Task Create_InvalidCode_RejectedWithFieldError_AndCacheUntouched(string code)
    {
        var fixture = new Fixture();

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => fixture.Service.CreateAsync(new CreateBranchRequest("Dhaka", code)));

        Assert.True(error.Errors.ContainsKey("code"), $"expected 'code' errors, got: {string.Join(",", error.Errors.Keys)}");
        Assert.Empty(fixture.Branches.Branches);
        Assert.Empty(fixture.Counters.Counters);
        Assert.Empty(fixture.Cache.RemovedKeys);
    }

    [Fact]
    public async Task Create_BlankName_RejectedWithFieldError()
    {
        var fixture = new Fixture();

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => fixture.Service.CreateAsync(new CreateBranchRequest("  ", "123")));

        Assert.True(error.Errors.ContainsKey("name"));
        Assert.Empty(fixture.Cache.RemovedKeys);
    }

    [Fact]
    public async Task List_UsesCache_WhenPopulated_AndPopulatesOnMiss()
    {
        var fixture = new Fixture();
        fixture.Branches.Branches[Guid.NewGuid()] = Branch.Create("Cached Branch", "456");

        var first = await fixture.Service.ListAsync(page: 1, pageSize: 20);
        Assert.Equal(1, first.TotalCount);
        Assert.Equal("456", first.Items[0].Code);
        Assert.Equal(1, fixture.Branches.ListCallCount);
        Assert.Equal(1, fixture.Cache.SetCount);

        // Second call is served from cache (repository not queried again).
        var second = await fixture.Service.ListAsync(page: 1, pageSize: 20);
        Assert.Equal(1, second.TotalCount);
        Assert.Equal(1, fixture.Branches.ListCallCount);
    }

    [Fact]
    public async Task Get_MissingBranch_ThrowsNotFound()
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<NotFoundException>(
            () => fixture.Service.GetAsync(Guid.NewGuid()));
    }
}
