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

/// <summary>
/// Admission outcome. `initialDueAmount` equals the server-calculated
/// `totalPayable` (no payments exist yet at admission time).
/// </summary>
public sealed record AdmissionResponse(
    StudentResponse Student,
    ProgramResponse Program,
    BranchResponse Branch,
    IReadOnlyList<StudentCourseResponse> Courses,
    long InitialDueAmount)
{
    public static AdmissionResponse From(AdmissionResult result)
        => new(
            StudentResponse.From(result.Student),
            ProgramResponse.From(result.Program),
            BranchResponse.From(result.Branch),
            result.Student.StudentCourses.Select(StudentCourseResponse.From).ToList(),
            result.Student.TotalPayable);
}
