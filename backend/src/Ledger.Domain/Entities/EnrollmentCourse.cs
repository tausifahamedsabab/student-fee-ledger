using Ledger.Domain.Common;

namespace Ledger.Domain.Entities;

/// <summary>
/// Join entity between an enrollment and a course. The fee is a snapshot
/// taken at enrollment time and never changes afterwards.
/// </summary>
public class EnrollmentCourse : Entity
{
    public Guid EnrollmentId { get; private set; }

    public Guid CourseId { get; private set; }

    /// <summary>Fee in whole Taka captured when the enrollment was created.</summary>
    public long FeeAmount { get; private set; }

    public virtual Enrollment Enrollment { get; private set; } = null!;

    public virtual Course Course { get; private set; } = null!;

    private EnrollmentCourse()
    {
    }

    public EnrollmentCourse(Guid id, Guid enrollmentId, Guid courseId, long feeAmount)
        : base(id)
    {
        EnrollmentId = Guard.RequireNotEmptyGuid(enrollmentId, nameof(enrollmentId));
        CourseId = Guard.RequireNotEmptyGuid(courseId, nameof(courseId));
        Guard.RequireGreaterThanOrEqualToZero(feeAmount, nameof(feeAmount));
        FeeAmount = feeAmount;
    }

    internal static EnrollmentCourse CreateSnapshot(Guid enrollmentId, Guid courseId, long feeAmount)
        => new(Guid.NewGuid(), enrollmentId, courseId, feeAmount);
}
