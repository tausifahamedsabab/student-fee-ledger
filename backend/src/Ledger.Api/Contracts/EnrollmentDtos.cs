using System.ComponentModel.DataAnnotations;
using Ledger.Domain.Entities;

namespace Ledger.Api.Contracts;

public sealed record CreateEnrollmentRequest(
    [Required] Guid StudentId,
    [Required] Guid BranchId,
    [Required, MinLength(1)] IReadOnlyList<Guid> CourseIds,
    [Range(0, 100)] decimal DiscountPercent = 0m,
    DateTimeOffset? EnrolledAtUtc = null);

public sealed record AddCourseRequest(
    [Required] Guid CourseId);

public sealed record EnrollmentCourseResponse(
    Guid Id,
    Guid EnrollmentId,
    Guid CourseId,
    long FeeAmount)
{
    public static EnrollmentCourseResponse From(EnrollmentCourse enrollmentCourse)
        => new(
            enrollmentCourse.Id,
            enrollmentCourse.EnrollmentId,
            enrollmentCourse.CourseId,
            enrollmentCourse.FeeAmount);
}

public sealed record EnrollmentResponse(
    Guid Id,
    Guid StudentId,
    Guid BranchId,
    string Status,
    decimal DiscountPercent,
    DateTimeOffset EnrolledAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    long TotalFeeAmount,
    long DiscountAmount,
    long PayableAmount,
    long? NetPaidAmount,
    long? OutstandingAmount,
    IReadOnlyList<EnrollmentCourseResponse> Courses)
{
    public static EnrollmentResponse From(Enrollment enrollment, long? netPaidAmount = null)
        => new(
            enrollment.Id,
            enrollment.StudentId,
            enrollment.BranchId,
            enrollment.Status.ToString(),
            enrollment.DiscountPercent,
            enrollment.EnrolledAtUtc,
            enrollment.CreatedAtUtc,
            enrollment.UpdatedAtUtc,
            enrollment.TotalFeeAmount,
            enrollment.DiscountAmount,
            enrollment.PayableAmount,
            netPaidAmount,
            netPaidAmount.HasValue ? enrollment.GetOutstandingAmount(netPaidAmount.Value) : null,
            enrollment.EnrollmentCourses.Select(EnrollmentCourseResponse.From).ToList());
}
