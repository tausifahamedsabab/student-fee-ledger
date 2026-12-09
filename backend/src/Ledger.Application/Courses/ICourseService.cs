using Ledger.Application.Common.Models;
using Ledger.Domain.Entities;

namespace Ledger.Application.Courses;

public sealed record CreateCourseRequest(Guid ProgramId, string Name, long FeeAmount);

public interface ICourseService
{
    Task<Course> CreateAsync(CreateCourseRequest request, CancellationToken cancellationToken = default);

    Task<PagedResult<Course>> ListAsync(
        Guid? programId = null,
        int? page = null,
        int? pageSize = null,
        CancellationToken cancellationToken = default);

    Task<Course> GetAsync(Guid id, CancellationToken cancellationToken = default);
}
