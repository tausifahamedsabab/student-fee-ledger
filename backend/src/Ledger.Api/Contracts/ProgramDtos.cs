using System.ComponentModel.DataAnnotations;
using Ledger.Application.Programs;
using Ledger.Domain.Entities;

namespace Ledger.Api.Contracts;

public sealed record CreateProgramCourseRequest(
    [Required, MaxLength(200)] string Name,
    // JSON field `fee` per the B3 contract; whole Taka, must be positive
    // (enforced by FluentValidation in the Application layer).
    long Fee);

public sealed record CreateProgramRequest(
    [Required, MaxLength(200)] string Name,
    [Required, MinLength(1)] IReadOnlyList<CreateProgramCourseRequest> Courses);

public sealed record ProgramCourseResponse(Guid Id, string Name, long FeeAmount)
{
    public static ProgramCourseResponse From(Course course)
        => new(course.Id, course.Name, course.FeeAmount);

    public static ProgramCourseResponse From(ProgramCourseDto course)
        => new(course.Id, course.Name, course.FeeAmount);
}

public sealed record ProgramResponse(
    Guid Id,
    string Name,
    IReadOnlyList<ProgramCourseResponse> Courses,
    bool IsActive = true)
{
    public static ProgramResponse From(Ledger.Domain.Entities.Program program)
        => new(
            program.Id,
            program.Name,
            program.Courses.Select(ProgramCourseResponse.From).ToList(),
            program.IsActive);

    public static ProgramResponse From(ProgramDto program)
        => new(
            program.Id,
            program.Name,
            program.Courses.Select(ProgramCourseResponse.From).ToList(),
            program.IsActive);
}

/// <summary>Soft-archive (false) or restore (true) a program; nothing is deleted.</summary>
public sealed record UpdateProgramStatusRequest(bool IsActive);
