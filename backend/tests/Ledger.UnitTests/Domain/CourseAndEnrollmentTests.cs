using Ledger.Domain.Common;
using Ledger.Domain.Entities;
using Ledger.Domain.Enums;

namespace Ledger.UnitTests.Domain;

public class CourseAndEnrollmentTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static (Guid BranchId, Guid StudentId) Ids()
        => (Guid.NewGuid(), Guid.NewGuid());

    [Fact]
    public void Course_Create_RejectsNegativeFee()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Course.Create(Guid.NewGuid(), "Math", "MATH", -1, Now));
    }

    [Fact]
    public void Course_Create_AllowsZeroFeeAndStoresLongAmount()
    {
        var course = Course.Create(Guid.NewGuid(), "Math", "math", 0, Now);

        Assert.Equal(0L, course.FeeAmount);
        Assert.Equal("MATH", course.Code);
        Assert.IsType<long>(course.FeeAmount);
    }

    [Fact]
    public void Course_ChangeFee_RejectsNegativeFee()
    {
        var course = Course.Create(Guid.NewGuid(), "Math", "MATH", 1000, Now);

        Assert.Throws<ArgumentOutOfRangeException>(() => course.ChangeFee(-5, Now.AddDays(1)));
        Assert.Equal(1000L, course.FeeAmount);
    }

    [Fact]
    public void Enrollment_AddCourse_SnapshotsFeeSoLaterCourseFeeChangeDoesNotAffectIt()
    {
        var (branchId, studentId) = Ids();
        var course = Course.Create(branchId, "Math", "MATH", 5000, Now);
        var enrollment = Enrollment.Create(studentId, branchId, Now);

        enrollment.AddCourse(course);
        course.ChangeFee(9000, Now.AddDays(1));

        Assert.Equal(5000L, enrollment.TotalFeeAmount);
        Assert.Contains(enrollment.EnrollmentCourses, c => c.CourseId == course.Id && c.FeeAmount == 5000L);
    }

    [Fact]
    public void Enrollment_AddCourse_RejectsCourseFromAnotherBranch()
    {
        var (branchId, studentId) = Ids();
        var otherBranchCourse = Course.Create(Guid.NewGuid(), "Math", "MATH", 5000, Now);
        var enrollment = Enrollment.Create(studentId, branchId, Now);

        Assert.Throws<DomainException>(() => enrollment.AddCourse(otherBranchCourse));
        Assert.Empty(enrollment.EnrollmentCourses);
    }

    [Fact]
    public void Enrollment_AddCourse_RejectsDuplicateCourse()
    {
        var (branchId, studentId) = Ids();
        var course = Course.Create(branchId, "Math", "MATH", 5000, Now);
        var enrollment = Enrollment.Create(studentId, branchId, Now);

        enrollment.AddCourse(course);

        Assert.Throws<DomainException>(() => enrollment.AddCourse(course));
        Assert.Single(enrollment.EnrollmentCourses);
    }

    [Fact]
    public void Enrollment_Cancel_PreventsFurtherChanges()
    {
        var (branchId, studentId) = Ids();
        var course = Course.Create(branchId, "Math", "MATH", 5000, Now);
        var enrollment = Enrollment.Create(studentId, branchId, Now);

        enrollment.Cancel(Now.AddDays(1));

        Assert.Equal(EnrollmentStatus.Cancelled, enrollment.Status);
        Assert.Throws<DomainException>(() => enrollment.AddCourse(course));
        Assert.Throws<DomainException>(() => enrollment.SetDiscountPercent(10m, Now.AddDays(2)));
        Assert.Throws<DomainException>(() => enrollment.Cancel(Now.AddDays(3)));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("100.01")]
    [InlineData("101")]
    public void Enrollment_RejectsDiscountOutsideZeroTo100(string discountPercent)
    {
        var (branchId, studentId) = Ids();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => Enrollment.Create(studentId, branchId, Now, decimal.Parse(discountPercent)));
    }

    [Fact]
    public void Enrollment_Totals_UseDiscountPercent()
    {
        var (branchId, studentId) = Ids();
        var enrollment = Enrollment.Create(studentId, branchId, Now, discountPercent: 10m);
        enrollment.AddCourse(Guid.NewGuid(), 1000L);
        enrollment.AddCourse(Guid.NewGuid(), 500L);

        Assert.Equal(1500L, enrollment.TotalFeeAmount);
        Assert.Equal(150L, enrollment.DiscountAmount);
        Assert.Equal(1350L, enrollment.PayableAmount);
        Assert.Equal(350L, enrollment.GetOutstandingAmount(1000L));
    }

    [Fact]
    public void Enrollment_DiscountAmount_RoundsMidpointAwayFromZero_NotToEven()
    {
        // 250 * 5% = 12.5 -> 13 with AwayFromZero (banker's rounding would give 12).
        var (branchId, studentId) = Ids();
        var enrollment = Enrollment.Create(studentId, branchId, Now, discountPercent: 5m);
        enrollment.AddCourse(Guid.NewGuid(), 250L);

        Assert.Equal(13L, enrollment.DiscountAmount);
        Assert.Equal(237L, enrollment.PayableAmount);
    }

    [Fact]
    public void Enrollment_AddCourse_RejectsNegativeSnapshotFee()
    {
        var (branchId, studentId) = Ids();
        var enrollment = Enrollment.Create(studentId, branchId, Now);

        Assert.Throws<ArgumentOutOfRangeException>(() => enrollment.AddCourse(Guid.NewGuid(), -1L));
    }

    [Fact]
    public void Enrollment_GetOutstandingAmount_OverpaymentBecomesCreditBalance()
    {
        var (branchId, studentId) = Ids();
        var enrollment = Enrollment.Create(studentId, branchId, Now);
        enrollment.AddCourse(Guid.NewGuid(), 1000L);

        Assert.Equal(0L, enrollment.GetOutstandingAmount(1000L));
        // Overpaid by 250: negative outstanding means the student holds a credit.
        Assert.Equal(-250L, enrollment.GetOutstandingAmount(1250L));
        Assert.Throws<ArgumentOutOfRangeException>(() => enrollment.GetOutstandingAmount(-1L));
    }
}
