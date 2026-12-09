using System.ComponentModel.DataAnnotations;
using Ledger.Domain.Entities;

namespace Ledger.Api.Contracts;

public sealed record CreateCourseRequest(
    [Required] Guid BranchId,
    [Required, MaxLength(200)] string Name,
    [Required, MaxLength(50)] string Code,
    // Whole Taka (long). Non-negativity is enforced by the domain (400).
    long FeeAmount,
    [MaxLength(1000)] string? Description = null,
    [Range(1, int.MaxValue)] int? DurationMonths = null);

public sealed record CourseResponse(
    Guid Id,
    Guid BranchId,
    string Name,
    string Code,
    string? Description,
    long FeeAmount,
    int? DurationMonths,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc)
{
    public static CourseResponse From(Course course)
        => new(
            course.Id,
            course.BranchId,
            course.Name,
            course.Code,
            course.Description,
            course.FeeAmount,
            course.DurationMonths,
            course.IsActive,
            course.CreatedAtUtc,
            course.UpdatedAtUtc);
}
