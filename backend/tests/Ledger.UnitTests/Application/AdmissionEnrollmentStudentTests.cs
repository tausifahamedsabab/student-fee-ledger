using Ledger.Application.Admissions;
using Ledger.Application.Common.Exceptions;
using Ledger.Application.Common.Interfaces;
using Ledger.Application.Enrollments;
using Ledger.Application.Persistence.Repositories;
using Ledger.Application.Students;
using Ledger.Domain.Common;
using Ledger.Domain.Entities;
using Ledger.Domain.Enums;

namespace Ledger.UnitTests.Application;

public class AdmissionEnrollmentStudentTests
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
            bool activeOnly, int skip, int take, CancellationToken cancellationToken = default)
            => Task.FromResult<(IReadOnlyList<Branch>, int)>((Branches.Values.ToList(), Branches.Count));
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
            Guid? branchId, bool? activeOnly, int skip, int take, CancellationToken cancellationToken = default)
            => Task.FromResult<(IReadOnlyList<Course>, int)>((
                Courses.Values.Where(c => branchId == null || c.BranchId == branchId).ToList(),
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

        public Task<(IReadOnlyList<Student> Items, int TotalCount)> SearchAsync(
            Guid? branchId, string? searchTerm, int skip, int take, CancellationToken cancellationToken = default)
            => Task.FromResult<(IReadOnlyList<Student>, int)>((
                Students.Values.ToList(), Students.Count));
    }

    private sealed class FakeEnrollmentRepository : IEnrollmentRepository
    {
        public Dictionary<Guid, Enrollment> Enrollments { get; } = new();

        public Task<Enrollment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Enrollments.TryGetValue(id, out var e) ? e : null);

        public Task AddAsync(Enrollment enrollment, CancellationToken cancellationToken = default)
        {
            Enrollments[enrollment.Id] = enrollment;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<Enrollment>> ListByStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Enrollment>>(
                Enrollments.Values.Where(e => e.StudentId == studentId).ToList());

        public Task<(IReadOnlyList<Enrollment> Items, int TotalCount)> ListAsync(
            Guid? studentId, Guid? branchId, EnrollmentStatus? status, int skip, int take,
            CancellationToken cancellationToken = default)
            => Task.FromResult<(IReadOnlyList<Enrollment>, int)>((
                Enrollments.Values.ToList(), Enrollments.Count));
    }

    private sealed class FakePaymentRepository : IPaymentRepository
    {
        public List<Payment> Payments { get; } = new();

        public Task<Payment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Payments.FirstOrDefault(p => p.Id == id));

        public Task AddAsync(Payment payment, CancellationToken cancellationToken = default)
        {
            Payments.Add(payment);
            return Task.CompletedTask;
        }

        public Task AddReversalAsync(PaymentReversal reversal, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<IReadOnlyList<Payment>> ListByEnrollmentAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Payment>>(Payments.Where(p => p.EnrollmentId == enrollmentId).ToList());

        public Task<long> GetNetPaidAmountAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
            => Task.FromResult(Payments
                .Where(p => p.EnrollmentId == enrollmentId && !p.IsReversed)
                .Sum(p => p.Amount));

        public Task<IReadOnlyList<Payment>> GetByBranchAndPaidAtUtcRangeAsync(
            Guid branchId, DateTimeOffset fromUtcInclusive, DateTimeOffset toUtcExclusive,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Payment>>(
                Payments.Where(p => p.BranchId == branchId).ToList());
    }

    private sealed class Fixture
    {
        public FakeBranchRepository Branches { get; } = new();
        public FakeCourseRepository Courses { get; } = new();
        public FakeStudentRepository Students { get; } = new();
        public FakeEnrollmentRepository Enrollments { get; } = new();
        public FakePaymentRepository Payments { get; } = new();
        public FakeUnitOfWork UnitOfWork { get; } = new();
        public FakeClock Clock { get; } = new();

        public Branch BranchId => Branches.Branches.Values.Single();

        public Fixture()
        {
            var branch = Branch.Create("Dhaka Main", "DHK", Now);
            Branches.Branches[branch.Id] = branch;
        }

        public Course AddCourse(long fee, Guid? branchId = null, string code = "MATH")
        {
            var course = Course.Create(branchId ?? BranchId.Id, "Course " + code, code, fee, Now);
            Courses.Courses[course.Id] = course;
            return course;
        }
    }

    [Fact]
    public async Task Admit_SnapshotsCourseFees_AppliesDiscountAwayFromZero_AndPersistsStudentAndEnrollment()
    {
        var fixture = new Fixture();
        var c1 = fixture.AddCourse(1000L, code: "M1");
        var c2 = fixture.AddCourse(250L, code: "M2");
        var service = new AdmissionService(
            fixture.Branches, fixture.Courses, fixture.Students, fixture.Enrollments,
            fixture.UnitOfWork, fixture.Clock);

        var result = await service.AdmitAsync(new AdmitStudentRequest(
            fixture.BranchId.Id,
            "Ayesha Rahman",
            [c1.Id, c2.Id],
            DiscountPercent: 5m));

        Assert.Equal(fixture.BranchId.Id, result.Student.BranchId);
        Assert.Equal(1250L, result.Enrollment.TotalFeeAmount);
        // 1250 * 5% = 62.5 -> 63 (AwayFromZero; banker's rounding would give 62).
        Assert.Equal(63L, result.Enrollment.DiscountAmount);
        Assert.Equal(1187L, result.Enrollment.PayableAmount);
        Assert.Contains(fixture.Students.Students.Keys, id => id == result.Student.Id);
        Assert.Contains(fixture.Enrollments.Enrollments.Keys, id => id == result.Enrollment.Id);

        // Snapshot: later course fee changes do not affect the enrollment.
        c1.ChangeFee(9999L, Now.AddDays(1));
        Assert.Equal(1250L, result.Enrollment.TotalFeeAmount);
        Assert.Contains(result.Enrollment.EnrollmentCourses, c => c.CourseId == c1.Id && c.FeeAmount == 1000L);
    }

    [Fact]
    public async Task Admit_CourseFromAnotherBranch_IsRejected()
    {
        var fixture = new Fixture();
        var foreign = fixture.AddCourse(1000L, Guid.NewGuid(), "X1");
        var service = new AdmissionService(
            fixture.Branches, fixture.Courses, fixture.Students, fixture.Enrollments,
            fixture.UnitOfWork, fixture.Clock);

        await Assert.ThrowsAsync<DomainException>(() => service.AdmitAsync(
            new AdmitStudentRequest(fixture.BranchId.Id, "Ayesha", [foreign.Id])));
        Assert.Empty(fixture.Students.Students);
    }

    [Fact]
    public async Task Admit_MissingCourse_ThrowsNotFound()
    {
        var fixture = new Fixture();
        var service = new AdmissionService(
            fixture.Branches, fixture.Courses, fixture.Students, fixture.Enrollments,
            fixture.UnitOfWork, fixture.Clock);

        await Assert.ThrowsAsync<NotFoundException>(() => service.AdmitAsync(
            new AdmitStudentRequest(fixture.BranchId.Id, "Ayesha", [Guid.NewGuid()])));
    }

    [Fact]
    public async Task Admit_EmptyOrDuplicateCourses_ThrowsValidation()
    {
        var fixture = new Fixture();
        var course = fixture.AddCourse(1000L);
        var service = new AdmissionService(
            fixture.Branches, fixture.Courses, fixture.Students, fixture.Enrollments,
            fixture.UnitOfWork, fixture.Clock);

        await Assert.ThrowsAsync<ValidationException>(() => service.AdmitAsync(
            new AdmitStudentRequest(fixture.BranchId.Id, "Ayesha", [])));
        await Assert.ThrowsAsync<ValidationException>(() => service.AdmitAsync(
            new AdmitStudentRequest(fixture.BranchId.Id, "Ayesha", [course.Id, course.Id])));
    }

    [Fact]
    public async Task Enroll_StudentFromAnotherBranch_IsRejected()
    {
        var fixture = new Fixture();
        var course = fixture.AddCourse(1000L);
        var foreignStudent = Student.Create(Guid.NewGuid(), "Other Branch Student", Now);
        fixture.Students.Students[foreignStudent.Id] = foreignStudent;
        var service = new EnrollmentService(
            fixture.Enrollments, fixture.Students, fixture.Branches, fixture.Courses,
            fixture.UnitOfWork, fixture.Clock);

        await Assert.ThrowsAsync<DomainException>(() => service.CreateAsync(
            new CreateEnrollmentRequest(foreignStudent.Id, fixture.BranchId.Id, [course.Id])));
    }

    [Fact]
    public async Task Enrollment_AddCourseDuplicate_AndAddAfterCancel_AreRejected()
    {
        var fixture = new Fixture();
        var c1 = fixture.AddCourse(1000L, code: "A1");
        var c2 = fixture.AddCourse(500L, code: "A2");
        var student = Student.Create(fixture.BranchId.Id, "Karim", Now);
        fixture.Students.Students[student.Id] = student;
        var service = new EnrollmentService(
            fixture.Enrollments, fixture.Students, fixture.Branches, fixture.Courses,
            fixture.UnitOfWork, fixture.Clock);

        var enrollment = await service.CreateAsync(
            new CreateEnrollmentRequest(student.Id, fixture.BranchId.Id, [c1.Id]));

        await Assert.ThrowsAsync<DomainException>(
            () => service.AddCourseAsync(enrollment.Id, c1.Id));

        await service.CancelAsync(enrollment.Id);
        await Assert.ThrowsAsync<DomainException>(
            () => service.AddCourseAsync(enrollment.Id, c2.Id));
        await Assert.ThrowsAsync<DomainException>(
            () => service.CancelAsync(enrollment.Id));
    }

    [Fact]
    public async Task StudentDetails_ComputesNetPaidAndOutstandingExcludingReversals()
    {
        var fixture = new Fixture();
        var c1 = fixture.AddCourse(10000L);
        var student = Student.Create(fixture.BranchId.Id, "Karim", Now);
        fixture.Students.Students[student.Id] = student;
        var enrollment = Enrollment.Create(student.Id, fixture.BranchId.Id, Now, discountPercent: 10m);
        enrollment.AddCourse(c1);
        fixture.Enrollments.Enrollments[enrollment.Id] = enrollment;

        var posted = new Payment(Guid.NewGuid(), fixture.BranchId.Id, enrollment.Id, 1L, 4000L, PaymentMethod.Cash, Now, "cashier");
        var reversed = new Payment(Guid.NewGuid(), fixture.BranchId.Id, enrollment.Id, 2L, 1000L, PaymentMethod.Cash, Now, "cashier");
        PaymentReversal.CreateForPayment(reversed, "Mistake", "manager", Now.AddHours(1));
        fixture.Payments.Payments.Add(posted);
        fixture.Payments.Payments.Add(reversed);

        var service = new StudentService(fixture.Students, fixture.Enrollments, fixture.Payments);
        var details = await service.GetDetailsAsync(student.Id);

        var balance = Assert.Single(details.Enrollments);
        Assert.Equal(9000L, balance.Enrollment.PayableAmount);
        Assert.Equal(4000L, balance.NetPaidAmount);
        Assert.Equal(5000L, balance.OutstandingAmount);
    }

    [Fact]
    public async Task StudentDetails_MissingStudent_ThrowsNotFound()
    {
        var fixture = new Fixture();
        var service = new StudentService(fixture.Students, fixture.Enrollments, fixture.Payments);

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetDetailsAsync(Guid.NewGuid()));
    }
}
