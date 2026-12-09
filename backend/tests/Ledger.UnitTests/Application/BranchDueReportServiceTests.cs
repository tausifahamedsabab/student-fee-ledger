using Ledger.Application.Common.Exceptions;
using Ledger.Application.Persistence.Repositories;
using Ledger.Application.Reports;
using Ledger.Application.Students;
using Ledger.Domain.Entities;

namespace Ledger.UnitTests.Application;

public class BranchDueReportServiceTests
{
    private static readonly Guid BranchId = Guid.NewGuid();

    private sealed class FakeBranchRepository : IBranchRepository
    {
        public HashSet<Guid> Ids { get; } = new();

        public Task<Branch?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Ids.Contains(id) ? new Branch(id, "Test Branch", "123") : null);

        public Task AddAsync(Branch branch, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<(IReadOnlyList<Branch> Items, int TotalCount)> ListAsync(
            int page, int pageSize, CancellationToken cancellationToken = default)
            => Task.FromResult<(IReadOnlyList<Branch>, int)>(([], Ids.Count));
    }

    private sealed class FakeStudentRepository : IStudentRepository
    {
        public IReadOnlyList<BranchDueProgramResult> Rows { get; set; } = [];

        public Task<Student?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult<Student?>(null);

        public Task AddAsync(Student student, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<Student?> LockByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult<Student?>(null);

        public Task<(IReadOnlyList<StudentListItemDto> Items, int TotalCount)> SearchListAsync(
            Guid? branchId, Guid? programId, string? searchTerm, int skip, int take,
            CancellationToken cancellationToken = default)
            => Task.FromResult<(IReadOnlyList<StudentListItemDto>, int)>(([], 0));

        public Task<IReadOnlyList<BranchDueProgramResult>> GetBranchDueProgramsAsync(
            Guid branchId, CancellationToken cancellationToken = default)
            => Task.FromResult(Rows);
    }

    [Fact]
    public async Task GetAsync_SumsProgramRowsIntoBranchTotals()
    {
        var branches = new FakeBranchRepository();
        branches.Ids.Add(BranchId);
        var students = new FakeStudentRepository
        {
            Rows =
            [
                new BranchDueProgramResult(Guid.NewGuid(), "Program A", 2, 6000L),
                new BranchDueProgramResult(Guid.NewGuid(), "Program B", 1, 7000L),
                new BranchDueProgramResult(Guid.NewGuid(), "Program C", 0, 0L),
            ],
        };
        var service = new BranchDueReportService(branches, students);

        var result = await service.GetAsync(BranchId);

        Assert.Equal(13000L, result.TotalDueAmount);
        Assert.Equal(3, result.StudentCount);
        Assert.Equal(3, result.Programs.Count);
        Assert.Equal(BranchId, result.BranchId);
    }

    [Fact]
    public async Task GetAsync_ReturnsEmptyReport_ForBranchWithoutStudents()
    {
        var branches = new FakeBranchRepository();
        branches.Ids.Add(BranchId);
        var service = new BranchDueReportService(branches, new FakeStudentRepository());

        var result = await service.GetAsync(BranchId);

        Assert.Equal(0L, result.TotalDueAmount);
        Assert.Equal(0, result.StudentCount);
        Assert.Empty(result.Programs);
    }

    [Fact]
    public async Task GetAsync_ThrowsNotFound_ForUnknownBranch()
    {
        var service = new BranchDueReportService(new FakeBranchRepository(), new FakeStudentRepository());

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetAsync(Guid.NewGuid()));
    }
}
