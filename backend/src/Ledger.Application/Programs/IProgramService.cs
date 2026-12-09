using Ledger.Application.Common.Models;
using Ledger.Domain.Entities;

namespace Ledger.Application.Programs;

public sealed record CreateProgramCourseRequest(string Name, long FeeAmount);

public sealed record CreateProgramRequest(
    string Name,
    IReadOnlyList<CreateProgramCourseRequest> Courses);

/// <summary>Read DTO: program with its current courses and fees (also the cache payload shape).</summary>
public sealed record ProgramCourseDto(Guid Id, string Name, long FeeAmount)
{
    public static ProgramCourseDto From(Course course) => new(course.Id, course.Name, course.FeeAmount);
}

public sealed record ProgramDto(
    Guid Id,
    string Name,
    IReadOnlyList<ProgramCourseDto> Courses)
{
    public static ProgramDto From(Program program)
        => new(
            program.Id,
            program.Name,
            program.Courses.Select(ProgramCourseDto.From).ToList());
}

public interface IProgramService
{
    /// <summary>Creates a program with all its courses in one transaction; invalidates the programs cache on success.</summary>
    Task<Program> CreateAsync(CreateProgramRequest request, CancellationToken cancellationToken = default);

    Task<PagedResult<ProgramDto>> ListAsync(
        int? page = null,
        int? pageSize = null,
        CancellationToken cancellationToken = default);

    Task<ProgramDto> GetAsync(Guid id, CancellationToken cancellationToken = default);
}
