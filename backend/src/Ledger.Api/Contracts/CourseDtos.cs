using System.ComponentModel.DataAnnotations;
using Ledger.Domain.Entities;

namespace Ledger.Api.Contracts;

public sealed record CreateCourseRequest(
    [Required] Guid ProgramId,
    [Required, MaxLength(200)] string Name,
    // Whole Taka (long, column `fee`). Non-negativity enforced by the domain (400).
    long FeeAmount);

/// <summary>PATCH body: JSON field `fee`, whole Taka, must be positive.</summary>
public sealed record UpdateCourseFeeRequest(long Fee);

public sealed record CourseResponse(Guid Id, Guid ProgramId, string Name, long FeeAmount)
{
    public static CourseResponse From(Course course)
        => new(course.Id, course.ProgramId, course.Name, course.FeeAmount);
}
