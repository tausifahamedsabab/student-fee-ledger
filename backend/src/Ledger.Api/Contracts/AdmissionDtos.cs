using System.ComponentModel.DataAnnotations;
using Ledger.Application.Admissions;

namespace Ledger.Api.Contracts;

public sealed record CreateAdmissionRequest(
    [Required] Guid BranchId,
    [Required] Guid ProgramId,
    [Required, MaxLength(200)] string Name,
    [Required, MaxLength(30)] string Mobile,
    [Required, MinLength(1)] IReadOnlyList<Guid> CourseIds,
    [Range(0, 100)] decimal DiscountPercent = 0m);

public sealed record AdmissionResponse(
    StudentResponse Student,
    IReadOnlyList<StudentCourseResponse> Courses)
{
    public static AdmissionResponse From(AdmissionResult result)
        => new(
            StudentResponse.From(result.Student),
            result.Student.StudentCourses.Select(StudentCourseResponse.From).ToList());
}
