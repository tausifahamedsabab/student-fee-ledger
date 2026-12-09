using Ledger.Application.Admissions;
using Ledger.Application.Common.Exceptions;
using Ledger.Application.Common.Interfaces;
using Ledger.Application.Persistence.Repositories;
using Ledger.Application.Students;
using Ledger.Domain.Common;
using Ledger.Domain.Entities;

namespace Ledger.UnitTests.Application;

public class AdmissionStudentTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(1);

        public async Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default)
            => await action(cancellationToken);
    }

    private sealed class FakeBranchRepository : IBranchRepository
    {
        public Dictionary<Guid, Branch> Branches { get; } = new();

        public Task<Branch?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Branches.TryGetValue(id, out var b) ? b : null);

        public Task AddAsync(Branch branch, CancellationToken cancellationToken = default)
        {
            Branches[branch.Id] = branch;
            return Task.CompletedTask;
        }

        public Task<(IReadOnlyList<Branch> Items, int TotalCount)> ListAsync(
            int skip, int take, CancellationToken cancellationToken = default)
            => Task.FromResult<(IReadOnlyList<Branch>, int)>((
                Branches.Values.ToList(), Branches.Count));
    }

    private sealed class FakeProgramRepository : IProgramRepository
    {
        public Dictionary<Guid, Program> Programs { get; } = new();

        public Task<Program?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Programs.TryGetValue(id, out var p) ? p : null);

        public Task AddAsync(Program program, CancellationToken cancellationToken = default)
        {
            Programs[program.Id] = program;
            return Task.CompletedTask;
        }

        public Task<(IReadOnlyList<Program> Items, int TotalCount)> ListAsync(
            int skip, int take, CancellationToken cancellationToken = default)
            => Task.FromResult<(IReadOnlyList<Program>, int)>((
                Programs.Values.ToList(), Programs.Count));
    }

    private sealed class FakeCourseRepository : ICourseRepository
    {
        public Dictionary<Guid, Course> Courses { get; } = new();

        public Task<Course?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Courses.TryGetValue(id, out var c) ? c : null);

        public Task AddAsync(Course course, CancellationToken cancellationToken = default)
        {
            Courses[course.Id] = course;
            return Task.CompletedTask;
        }

        public Task<(IReadOnlyList<Course> Items, int TotalCount)> ListAsync(
            Guid? programId, int skip, int take, CancellationToken cancellationToken = default)
            => Task.FromResult<(IReadOnlyList<Course>, int)>((
                Courses.Values.Where(c => programId == null || c.ProgramId == programId).ToList(),
                Courses.Count));
    }

    private sealed class FakeStudentRepository : IStudentRepository
    {
        public Dictionary<Guid, Student> Students { get; } = new();

        public Task<Student?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Students.TryGetValue(id, out var s) ? s : null);

        public Task AddAsync(Student student, CancellationToken cancellationToken = default)
        {
            Students[student.Id] = student;
            return Task.CompletedTask;
        }

        public Task<Student?> LockByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => GetByIdAsync(id, cancellationToken);

        public Task<(IReadOnlyList<StudentListItemDto> Items, int TotalCount)> SearchListAsync(
            Guid? branchId, Guid? programId, string? searchTerm, int skip, int take,
            CancellationToken cancellationToken = default)
            => Task.FromResult<(IReadOnlyList<StudentListItemDto>, int)>((
                [], Students.Count));

        public Task<IReadOnlyList<Ledger.Application.Reports.BranchDueProgramResult>> GetBranchDueProgramsAsync(
            Guid branchId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Ledger.Application.Reports.BranchDueProgramResult>>([]);
    }

    private sealed class FakePaymentRepository : IPaymentRepository
    {
        public List<Payment> Payments { get; } = new();

        public Task<Payment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Payments.FirstOrDefault(p => p.Id == id));

        public Task<Payment?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default)
            => Task.FromResult(Payments.FirstOrDefault(p => p.IdempotencyKey == idempotencyKey));

        public Task<PaymentReversal?> GetByPaymentIdAsync(Guid paymentId, CancellationToken cancellationToken = default)
            => Task.FromResult<PaymentReversal?>(null);

        public Task<PaymentReversal?> GetReversalByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default)
            => Task.FromResult<PaymentReversal?>(null);

        public Task AddAsync(Payment payment, CancellationToken cancellationToken = default)
        {
            Payments.Add(payment);
            return Task.CompletedTask;
        }

        public Task AddReversalAsync(PaymentReversal reversal, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<IReadOnlyList<Payment>> ListByStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Payment>>(Payments.Where(p => p.StudentId == studentId).ToList());


        public Task<IReadOnlyList<Ledger.Application.Students.PaymentHistoryItem>> ListHistoryByStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Ledger.Application.Students.PaymentHistoryItem>>([]);
        public Task<long> GetNetPaidAmountByStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
            => Task.FromResult(Payments.Where(p => p.StudentId == studentId && !p.IsReversed).Sum(p => p.Amount));

        public Task<IReadOnlyList<Ledger.Application.Reports.DailyReversalItem>> GetReversalsByBranchAndReversedAtRangeAsync(
            Guid branchId, DateTimeOffset fromUtcInclusive, DateTimeOffset toUtcExclusive,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Ledger.Application.Reports.DailyReversalItem>>([]);

        public Task<IReadOnlyList<Payment>> GetByBranchAndReceivedAtUtcRangeAsync(
            Guid branchId, DateTimeOffset fromUtcInclusive, DateTimeOffset toUtcExclusive,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Payment>>(
                Payments.Where(p => p.BranchId == branchId).ToList());
    }

    private sealed class Fixture
    {
        public FakeBranchRepository Branches { get; } = new();
        public FakeProgramRepository Programs { get; } = new();
        public FakeCourseRepository Courses { get; } = new();
        public FakeStudentRepository Students { get; } = new();
        public FakePaymentRepository Payments { get; } = new();
        public FakeUnitOfWork UnitOfWork { get; } = new();
        public FakeClock Clock { get; } = new();

        public Branch Branch { get; }
        public Program Program { get; }

        public Fixture()
        {
            Branch = Branch.Create("Dhaka Main", "123");
            Branches.Branches[Branch.Id] = Branch;
            Program = Program.Create("Class 6", Now);
            Programs.Programs[Program.Id] = Program;
        }

        public Course AddCourse(long fee, Guid? programId = null, string name = "Mathematics")
        {
            var course = Course.Create(programId ?? Program.Id, name, fee);
            Courses.Courses[course.Id] = course;
            return course;
        }

        public AdmissionService Admissions => new(Branches, Programs, Courses, Students, UnitOfWork, Clock);
    }

    [Fact]
    public async Task Admit_SnapshotsPerCourseFeesDiscountsAndStudentTotals()
    {
        var fixture = new Fixture();
        var c1 = fixture.AddCourse(1000L, name: "Mathematics");
        var c2 = fixture.AddCourse(250L, name: "Science");

        var result = await fixture.Admissions.AdmitAsync(new AdmitStudentRequest(
            fixture.Branch.Id, fixture.Program.Id, "Ayesha Rahman", "01712345678",
            [c1.Id, c2.Id], DiscountPercent: 5m));

        var student = result.Student;
        Assert.Equal(1250L, student.TotalFee);
        Assert.Equal(63L, student.TotalDiscount); // 50 + 13 (per-line AwayFromZero)
        Assert.Equal(1187L, student.TotalPayable);
        Assert.Contains(student.StudentCourses, c => c.CourseName == "Mathematics" && c.DiscountAmount == 50L && c.PayableAmount == 950L);
        Assert.Contains(student.StudentCourses, c => c.CourseName == "Science" && c.DiscountAmount == 13L && c.PayableAmount == 237L);

        // Snapshot survives later course changes.
        c1.ChangeFee(9999L);
        c1.Rename("Advanced Mathematics");
        var line = student.StudentCourses.Single(c => c.CourseId == c1.Id);
        Assert.Equal(1000L, line.FeeAmount);
        Assert.Equal("Mathematics", line.CourseName);
        Assert.Equal(1250L, student.TotalFee);
    }

    [Fact]
    public async Task Admit_CourseFromAnotherProgram_IsRejected()
    {
        var fixture = new Fixture();
        var foreign = fixture.AddCourse(1000L, Guid.NewGuid());
        await Assert.ThrowsAsync<DomainException>(() => fixture.Admissions.AdmitAsync(
            new AdmitStudentRequest(fixture.Branch.Id, fixture.Program.Id, "Ayesha", "01712345678", [foreign.Id])));
        Assert.Empty(fixture.Students.Students);
    }

    [Fact]
    public async Task Admit_MissingCourseOrProgram_ThrowsNotFound()
    {
        var fixture = new Fixture();
        await Assert.ThrowsAsync<NotFoundException>(() => fixture.Admissions.AdmitAsync(
            new AdmitStudentRequest(fixture.Branch.Id, fixture.Program.Id, "Ayesha", "01712345678", [Guid.NewGuid()])));
        var course = fixture.AddCourse(100L);
        await Assert.ThrowsAsync<NotFoundException>(() => fixture.Admissions.AdmitAsync(
            new AdmitStudentRequest(fixture.Branch.Id, Guid.NewGuid(), "Ayesha", "01712345678", [course.Id])));
    }

    [Fact]
    public async Task Admit_EmptyOrDuplicateCourses_ThrowsValidation()
    {
        var fixture = new Fixture();
        var course = fixture.AddCourse(1000L);

        await Assert.ThrowsAsync<ValidationException>(() => fixture.Admissions.AdmitAsync(
            new AdmitStudentRequest(fixture.Branch.Id, fixture.Program.Id, "Ayesha", "01712345678", [])));
        await Assert.ThrowsAsync<ValidationException>(() => fixture.Admissions.AdmitAsync(
            new AdmitStudentRequest(fixture.Branch.Id, fixture.Program.Id, "Ayesha", "01712345678", [course.Id, course.Id])));
    }

    [Theory]
    [InlineData("0171")]          // too short
    [InlineData("02712345678")]   // does not start with 01
    [InlineData("017123456789")]  // 12 digits
    [InlineData("0171234567A")]   // letter
    [InlineData("+8801712345678")] // international format, not 11-digit 01...
    [InlineData("")]              // empty
    public async Task Admit_InvalidBangladeshMobile_IsRejected(string mobile)
    {
        var fixture = new Fixture();
        var course = fixture.AddCourse(1000L);

        var error = await Assert.ThrowsAsync<ValidationException>(() => fixture.Admissions.AdmitAsync(
            new AdmitStudentRequest(fixture.Branch.Id, fixture.Program.Id, "Ayesha", mobile, [course.Id])));

        Assert.True(error.Errors.ContainsKey("mobile"));
        Assert.Empty(fixture.Students.Students);
    }

    [Theory]
    [InlineData("01312345678")]
    [InlineData("01912345678")]
    public async Task Admit_ValidBangladeshMobile_IsAccepted(string mobile)
    {
        var fixture = new Fixture();
        var course = fixture.AddCourse(1000L);

        var result = await fixture.Admissions.AdmitAsync(
            new AdmitStudentRequest(fixture.Branch.Id, fixture.Program.Id, "Ayesha", mobile, [course.Id]));

        Assert.Equal(mobile, result.Student.Mobile);
        Assert.Single(fixture.Students.Students);
    }

    [Fact]
    public async Task Admit_DiscountWithMoreThanTwoDecimalPlaces_IsRejected()
    {
        var fixture = new Fixture();
        var course = fixture.AddCourse(1000L);

        var error = await Assert.ThrowsAsync<ValidationException>(() => fixture.Admissions.AdmitAsync(
            new AdmitStudentRequest(fixture.Branch.Id, fixture.Program.Id, "Ayesha", "01712345678",
                [course.Id], DiscountPercent: 12.345m)));

        Assert.True(error.Errors.ContainsKey("discountPercent"));
        Assert.Empty(fixture.Students.Students);
    }

    [Fact]
    public async Task StudentDetails_ComputesNetPaidAndDueExcludingReversals()
    {
        var fixture = new Fixture();
        var course = fixture.AddCourse(10000L);
        var result = await fixture.Admissions.AdmitAsync(new AdmitStudentRequest(
            fixture.Branch.Id, fixture.Program.Id, "Karim", "01812345678", [course.Id], DiscountPercent: 10m));
        var student = result.Student;

        var posted = new Payment(Guid.NewGuid(), student.Id, fixture.Branch.Id, "1230000001", 4000L, Now, Guid.NewGuid().ToString());
        var reversed = new Payment(Guid.NewGuid(), student.Id, fixture.Branch.Id, "1230000002", 1000L, Now, Guid.NewGuid().ToString());
        PaymentReversal.CreateForPayment(reversed, "Mistake", Guid.NewGuid().ToString(), Now.AddHours(1));
        fixture.Payments.Payments.Add(posted);
        fixture.Payments.Payments.Add(reversed);

        var service = new StudentService(fixture.Students, fixture.Payments);
        var details = await service.GetDetailsAsync(student.Id);

        Assert.Equal(9000L, details.Student.TotalPayable);
        Assert.Equal(4000L, details.NetPaidAmount);
        Assert.Equal(5000L, details.DueAmount);
        Assert.Single(details.Student.StudentCourses);
    }

    [Fact]
    public async Task StudentDetails_MissingStudent_ThrowsNotFound()
    {
        var fixture = new Fixture();
        var service = new StudentService(fixture.Students, fixture.Payments);

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetDetailsAsync(Guid.NewGuid()));
    }
}
