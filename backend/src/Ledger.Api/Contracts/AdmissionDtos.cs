using System.ComponentModel.DataAnnotations;
using Ledger.Application.Admissions;

namespace Ledger.Api.Contracts;

public sealed record CreateAdmissionRequest(
    [Required] Guid BranchId,
    [Required, MaxLength(200)] string FullName,
    [Required, MinLength(1)] IReadOnlyList<Guid> CourseIds,
    [Range(0, 100)] decimal DiscountPercent = 0m,
    [MaxLength(50)] string? StudentCode = null,
    [MaxLength(30)] string? Phone = null,
    [EmailAddress, MaxLength(256)] string? Email = null,
    DateTimeOffset? EnrolledAtUtc = null);

public sealed record AdmissionResponse(
    StudentResponse Student,
    EnrollmentResponse Enrollment)
{
    public static AdmissionResponse From(AdmissionResult result)
        => new(
            StudentResponse.From(result.Student),
            EnrollmentResponse.From(result.Enrollment));
}
