using Ledger.Domain.Common;
using Ledger.Domain.Enums;
using Ledger.Domain.Services;

namespace Ledger.Domain.Entities;

/// <summary>
/// Enrollment of a student at a branch for one or more courses, with an
/// optional percentage discount. Totals are derived from the per-course
/// fee snapshots; <see cref="DiscountAmount"/> uses AwayFromZero rounding.
/// </summary>
public class Enrollment : Entity
{
    private readonly List<EnrollmentCourse> _enrollmentCourses = new();

    public Guid StudentId { get; private set; }

    public Guid BranchId { get; private set; }

    public EnrollmentStatus Status { get; private set; }

    /// <summary>Discount percentage, 0-100 (decimal, never a floating-point type).</summary>
    public decimal DiscountPercent { get; private set; }

    public DateTimeOffset EnrolledAtUtc { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public virtual Student Student { get; private set; } = null!;

    public virtual Branch Branch { get; private set; } = null!;

    public IReadOnlyCollection<EnrollmentCourse> EnrollmentCourses => _enrollmentCourses;

    public virtual ICollection<Payment> Payments { get; private set; } = new List<Payment>();

    /// <summary>Sum of the snapshotted course fees, in whole Taka.</summary>
    public long TotalFeeAmount => _enrollmentCourses.Sum(c => c.FeeAmount);

    /// <summary>Discount in whole Taka, rounded AwayFromZero.</summary>
    public long DiscountAmount => FeeCalculator.CalculateDiscountAmount(TotalFeeAmount, DiscountPercent);

    /// <summary>Amount still expected from the student before payments.</summary>
    public long PayableAmount => FeeCalculator.CalculatePayableAmount(TotalFeeAmount, DiscountPercent);

    private Enrollment()
    {
    }

    public Enrollment(
        Guid id,
        Guid studentId,
        Guid branchId,
        DateTimeOffset enrolledAtUtc,
        decimal discountPercent = 0m)
        : base(id)
    {
        StudentId = Guard.RequireNotEmptyGuid(studentId, nameof(studentId));
        BranchId = Guard.RequireNotEmptyGuid(branchId, nameof(branchId));
        FeeCalculator.ValidateDiscountPercent(discountPercent);
        DiscountPercent = discountPercent;
        Guard.RequireUtc(enrolledAtUtc, nameof(enrolledAtUtc));
        EnrolledAtUtc = enrolledAtUtc;
        CreatedAtUtc = enrolledAtUtc;
        UpdatedAtUtc = enrolledAtUtc;
        Status = EnrollmentStatus.Active;
    }

    public static Enrollment Create(
        Guid studentId,
        Guid branchId,
        DateTimeOffset enrolledAtUtc,
        decimal discountPercent = 0m)
        => new(Guid.NewGuid(), studentId, branchId, enrolledAtUtc, discountPercent);

    /// <summary>
    /// Adds a course, snapshotting its current fee. The course must belong
    /// to the enrollment's branch and must not already be on the enrollment.
    /// </summary>
    public EnrollmentCourse AddCourse(Course course)
    {
        ArgumentNullException.ThrowIfNull(course);
        EnsureActive();
        if (course.BranchId != BranchId)
        {
            throw new DomainException("A course from another branch cannot be added to this enrollment.");
        }

        return AddCourse(course.Id, course.FeeAmount);
    }

    public EnrollmentCourse AddCourse(Guid courseId, long feeAmountSnapshot)
    {
        Guard.RequireNotEmptyGuid(courseId, nameof(courseId));
        Guard.RequireGreaterThanOrEqualToZero(feeAmountSnapshot, nameof(feeAmountSnapshot));
        EnsureActive();
        if (_enrollmentCourses.Any(c => c.CourseId == courseId))
        {
            throw new DomainException("This course is already part of the enrollment.");
        }

        var enrollmentCourse = EnrollmentCourse.CreateSnapshot(Id, courseId, feeAmountSnapshot);
        _enrollmentCourses.Add(enrollmentCourse);
        return enrollmentCourse;
    }

    public void SetDiscountPercent(decimal discountPercent, DateTimeOffset updatedAtUtc)
    {
        EnsureActive();
        FeeCalculator.ValidateDiscountPercent(discountPercent);
        DiscountPercent = discountPercent;
        UpdatedAtUtc = Guard.RequireUtc(updatedAtUtc, nameof(updatedAtUtc));
    }

    public void Cancel(DateTimeOffset cancelledAtUtc)
    {
        if (Status == EnrollmentStatus.Cancelled)
        {
            throw new DomainException("Enrollment is already cancelled.");
        }

        Status = EnrollmentStatus.Cancelled;
        UpdatedAtUtc = Guard.RequireUtc(cancelledAtUtc, nameof(cancelledAtUtc));
    }

    /// <summary>
    /// Outstanding balance after net payments (payments minus reversals).
    /// The caller supplies the net paid amount (which must not be negative);
    /// a negative result means the student has overpaid and holds a credit.
    /// </summary>
    public long GetOutstandingAmount(long netPaidAmount)
    {
        Guard.RequireGreaterThanOrEqualToZero(netPaidAmount, nameof(netPaidAmount));
        return PayableAmount - netPaidAmount;
    }

    private void EnsureActive()
    {
        if (Status != EnrollmentStatus.Active)
        {
            throw new DomainException("Cancelled enrollments cannot be modified.");
        }
    }
}
