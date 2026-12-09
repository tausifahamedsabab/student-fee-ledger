using Ledger.Application.Common.Exceptions;
using Ledger.Application.Persistence.Repositories;
using Ledger.Application.Students;
using Ledger.Domain.Entities;

namespace Ledger.UnitTests.Application;

public class StudentListServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private sealed class FakeStudentRepository : IStudentRepository
    {
        public Dictionary<Guid, Student> Students { get; } = new();
        public List<StudentListItemDto> ListItems { get; } = [];
        public int SearchListCallCount { get; private set; }

        public Task<Student?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Students.TryGetValue(id, out var s) ? s : null);

        public Task<Student?> LockByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => GetByIdAsync(id, cancellationToken);

        public Task AddAsync(Student student, CancellationToken cancellationToken = default)
        {
            Students[student.Id] = student;
            return Task.CompletedTask;
        }

        public Task<(IReadOnlyList<StudentListItemDto> Items, int TotalCount)> SearchListAsync(
            Guid? branchId, Guid? programId, string? searchTerm, int skip, int take,
            CancellationToken cancellationToken = default)
        {
            SearchListCallCount++;
            return Task.FromResult<(IReadOnlyList<StudentListItemDto>, int)>((
                ListItems.Skip(skip).Take(take).ToList(), ListItems.Count));
        }

        public Task<IReadOnlyList<Ledger.Application.Reports.BranchDueProgramResult>> GetBranchDueProgramsAsync(
            Guid branchId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Ledger.Application.Reports.BranchDueProgramResult>>([]);
    }

    private sealed class FakePaymentRepository : IPaymentRepository
    {
        public long NetPaid { get; set; }
        public List<PaymentHistoryItem> History { get; } = [];

        public Task<Payment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult<Payment?>(null);

        public Task<Payment?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default)
            => Task.FromResult<Payment?>(null);

        public Task<PaymentReversal?> GetByPaymentIdAsync(Guid paymentId, CancellationToken cancellationToken = default)
            => Task.FromResult<PaymentReversal?>(null);

        public Task<PaymentReversal?> GetReversalByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default)
            => Task.FromResult<PaymentReversal?>(null);

        public Task AddAsync(Payment payment, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task AddReversalAsync(PaymentReversal reversal, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<IReadOnlyList<Payment>> ListByStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Payment>>([]);

        public Task<IReadOnlyList<PaymentHistoryItem>> ListHistoryByStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<PaymentHistoryItem>>(History);

        public Task<long> GetNetPaidAmountByStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
            => Task.FromResult(NetPaid);

        public Task<IReadOnlyList<Ledger.Application.Reports.DailyReversalItem>> GetReversalsByBranchAndReversedAtRangeAsync(
            Guid branchId, DateTimeOffset fromUtcInclusive, DateTimeOffset toUtcExclusive,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Ledger.Application.Reports.DailyReversalItem>>([]);

        public Task<IReadOnlyList<Payment>> GetByBranchAndReceivedAtUtcRangeAsync(
            Guid branchId, DateTimeOffset fromUtcInclusive, DateTimeOffset toUtcExclusive,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Payment>>([]);
    }

    private static StudentListItemDto Row(string name, long totalPaid, long due)
        => new(
            Guid.NewGuid(), name, "01712345678",
            Guid.NewGuid(), "Class 6",
            Guid.NewGuid(), "Main Branch",
            0m, 10000L, 0L, 10000L, totalPaid, due, Now);

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Search_InvalidPage_IsValidationError(int page)
    {
        var students = new FakeStudentRepository();
        var service = new StudentService(students, new FakePaymentRepository());

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.SearchAsync(page: page));

        Assert.True(error.Errors.ContainsKey("page"));
        Assert.Equal(0, students.SearchListCallCount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(101)]
    public async Task Search_InvalidPageSize_IsValidationError(int pageSize)
    {
        var students = new FakeStudentRepository();
        var service = new StudentService(students, new FakePaymentRepository());

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => service.SearchAsync(pageSize: pageSize));

        Assert.True(error.Errors.ContainsKey("pageSize"));
        Assert.Equal(0, students.SearchListCallCount);
    }

    [Fact]
    public async Task Search_DefaultsToFirstPageOf20_AndPassesThroughTotals()
    {
        var students = new FakeStudentRepository();
        students.ListItems.Add(Row("Alpha", totalPaid: 4000L, due: 6000L));
        students.ListItems.Add(Row("Beta", totalPaid: 0L, due: 10000L));
        var service = new StudentService(students, new FakePaymentRepository());

        var result = await service.SearchAsync();

        Assert.Equal(1, result.Page);
        Assert.Equal(20, result.PageSize);
        Assert.Equal(2, result.TotalCount);
        Assert.Equal(4000L, result.Items[0].TotalPaid);
        Assert.Equal(6000L, result.Items[0].Due);
        Assert.Equal(0L, result.Items[1].TotalPaid);
        Assert.Equal(10000L, result.Items[1].Due);
    }

    [Fact]
    public async Task Search_SecondPage_SlicesAfterSkip()
    {
        var students = new FakeStudentRepository();
        students.ListItems.Add(Row("One", 0L, 10000L));
        students.ListItems.Add(Row("Two", 0L, 10000L));
        students.ListItems.Add(Row("Three", 0L, 10000L));
        var service = new StudentService(students, new FakePaymentRepository());

        var result = await service.SearchAsync(page: 2, pageSize: 2);

        Assert.Equal(2, result.Page);
        Assert.Equal(3, result.TotalCount);
        Assert.Equal(2, result.TotalPages);
        var item = Assert.Single(result.Items);
        Assert.Equal("Three", item.Name);
    }

    [Fact]
    public async Task GetDetails_IncludesHistoryAndCalculatedDue()
    {
        var students = new FakeStudentRepository();
        var payments = new FakePaymentRepository { NetPaid = 4000L };
        var programId = Guid.NewGuid();
        var course = Course.Create(programId, "Mathematics", 10000L);
        var student = Student.Admit(
            Guid.NewGuid(), programId, "Karim", "01812345678", 10m, [course], Now);
        students.Students[student.Id] = student;

        var reversedAt = Now.AddHours(2);
        payments.History.Add(new PaymentHistoryItem(
            Guid.NewGuid(), "1230000002", 3000L, Now.AddHours(1),
            Guid.NewGuid(), "Main Branch", true, "Wrong amount", reversedAt));
        payments.History.Add(new PaymentHistoryItem(
            Guid.NewGuid(), "1230000001", 4000L, Now,
            Guid.NewGuid(), "Main Branch", false, null, null));

        var service = new StudentService(students, payments);
        var details = await service.GetDetailsAsync(student.Id);

        Assert.Equal(9000L, details.Student.TotalPayable);
        Assert.Equal(4000L, details.NetPaidAmount);
        Assert.Equal(5000L, details.DueAmount);
        Assert.Equal(2, details.Payments.Count);
        Assert.True(details.Payments[0].IsReversed);
        Assert.Equal("Wrong amount", details.Payments[0].ReversalReason);
        Assert.Equal(reversedAt, details.Payments[0].ReversedAtUtc);
        Assert.False(details.Payments[1].IsReversed);
        Assert.Null(details.Payments[1].ReversalReason);
    }

    [Fact]
    public async Task GetDetails_MissingStudent_ThrowsNotFound()
    {
        var service = new StudentService(new FakeStudentRepository(), new FakePaymentRepository());

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetDetailsAsync(Guid.NewGuid()));
    }
}
