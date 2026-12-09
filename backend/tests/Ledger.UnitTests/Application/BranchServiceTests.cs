using Ledger.Application.Branches;
using Ledger.Application.Common.Exceptions;
using Ledger.Application.Common.Interfaces;
using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Entities;

namespace Ledger.UnitTests.Application;

public class BranchServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public bool InsideTransaction { get; private set; }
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
            InsideTransaction = true;
            try
            {
                var result = await action(cancellationToken);
                TransactionCommitted = true;
                return result;
            }
            finally
            {
                InsideTransaction = false;
            }
        }
    }

    private sealed class FakeBranchRepository : IBranchRepository
    {
        public Dictionary<Guid, Branch> Branches { get; } = new();

        public Task<Branch?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Branches.TryGetValue(id, out var branch) ? branch : null);

        public Task AddAsync(Branch branch, CancellationToken cancellationToken = default)
        {
            Branches[branch.Id] = branch;
            return Task.CompletedTask;
        }

        public Task<(IReadOnlyList<Branch> Items, int TotalCount)> ListAsync(
            bool activeOnly, int skip, int take, CancellationToken cancellationToken = default)
            => Task.FromResult<(IReadOnlyList<Branch>, int)>((
                Branches.Values.ToList(), Branches.Count));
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

    [Fact]
    public async Task Create_CreatesBranchAndReceiptCounterInOneTransaction()
    {
        var uow = new FakeUnitOfWork();
        var branches = new FakeBranchRepository();
        var counters = new FakeCounterRepository();
        var service = new BranchService(branches, counters, uow, new FakeClock());

        var branch = await service.CreateAsync(new CreateBranchRequest(" Dhaka Main ", "dhk", "Road 1"));

        Assert.Equal("Dhaka Main", branch.Name);
        Assert.Equal("DHK", branch.Code);
        Assert.True(uow.TransactionCommitted);
        Assert.Equal(1, uow.SaveChangesCallCount);
        Assert.Single(counters.Counters);
        Assert.Equal(branch.Id, counters.Counters[0].BranchId);
        Assert.Equal(0L, counters.Counters[0].LastReceiptNumber);
        Assert.Contains(branch.Id, branches.Branches.Keys);
    }

    [Fact]
    public async Task Get_MissingBranch_ThrowsNotFound()
    {
        var service = new BranchService(
            new FakeBranchRepository(), new FakeCounterRepository(), new FakeUnitOfWork(), new FakeClock());

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.GetAsync(Guid.NewGuid()));
    }
}
