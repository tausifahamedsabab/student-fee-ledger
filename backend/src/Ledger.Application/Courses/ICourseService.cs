using Ledger.Application.Common.Models;
using Ledger.Domain.Entities;

namespace Ledger.Application.Courses;

public sealed record CreateCourseRequest(Guid ProgramId, string Name, long FeeAmount);

/// <summary>PATCH body: the course's new current fee in whole Taka (must be positive).</summary>
public sealed record UpdateCourseFeeRequest(long FeeAmount);

public interface ICourseService
{
    Task<Course> CreateAsync(CreateCourseRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates only the course's current fee. Existing student_courses
    /// snapshots are separate rows and are never modified. Invalidates the
    /// programs cache on success.
    /// </summary>
    Task<Course> UpdateFeeAsync(Guid id, UpdateCourseFeeRequest request, CancellationToken cancellationToken = default);

    Task<PagedResult<Course>> ListAsync(
        Guid? programId = null,
        int? page = null,
        int? pageSize = null,
        CancellationToken cancellationToken = default);

    Task<Course> GetAsync(Guid id, CancellationToken cancellationToken = default);
}
