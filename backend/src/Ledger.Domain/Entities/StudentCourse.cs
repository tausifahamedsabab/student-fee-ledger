using Ledger.Domain.Common;
using Ledger.Domain.Services;

namespace Ledger.Domain.Entities;

/// <summary>
/// Required schema: student_courses(id, student_id, course_id, course_name,
/// fee, discount, payable). An immutable admission-time snapshot: the
/// course name and fee are copied at admission, and the per-course
/// discount (AwayFromZero) and payable are frozen thereafter.
/// </summary>
public class StudentCourse : Entity
{
    public Guid StudentId { get; private set; }

    public Guid CourseId { get; private set; }

    /// <summary>Course name snapshotted at admission.</summary>
    public string CourseName { get; private set; } = string.Empty;

    /// <summary>Snapshotted course fee in whole Taka.</summary>
    public long FeeAmount { get; private set; }

    /// <summary>Snapshotted discount for this course in whole Taka (AwayFromZero).</summary>
    public long DiscountAmount { get; private set; }

    /// <summary>Snapshotted payable for this course: fee − discount.</summary>
    public long PayableAmount { get; private set; }

    public virtual Student Student { get; private set; } = null!;

    public virtual Course Course { get; private set; } = null!;

    private StudentCourse()
    {
    }

    public StudentCourse(
        Guid id,
        Guid studentId,
        Guid courseId,
        string courseName,
        long feeAmount,
        long discountAmount,
        long payableAmount)
        : base(id)
    {
        StudentId = Guard.RequireNotEmptyGuid(studentId, nameof(studentId));
        CourseId = Guard.RequireNotEmptyGuid(courseId, nameof(courseId));
        CourseName = Guard.RequireRequiredString(courseName, nameof(courseName), 200);
        Guard.RequireGreaterThanOrEqualToZero(feeAmount, nameof(feeAmount));
        Guard.RequireGreaterThanOrEqualToZero(discountAmount, nameof(discountAmount));
        Guard.RequireGreaterThanOrEqualToZero(payableAmount, nameof(payableAmount));
        if (checked(feeAmount - discountAmount) != payableAmount)
        {
            throw new DomainException("Student course payable must equal fee minus discount.");
        }

        FeeAmount = feeAmount;
        DiscountAmount = discountAmount;
        PayableAmount = payableAmount;
    }

    internal static StudentCourse FromCourse(Guid studentId, Course course, decimal discountPercent)
    {
        var discount = FeeCalculator.CalculateDiscountAmount(course.FeeAmount, discountPercent);
        return new StudentCourse(
            Guid.NewGuid(),
            studentId,
            course.Id,
            course.Name,
            course.FeeAmount,
            discount,
            checked(course.FeeAmount - discount));
    }
}
