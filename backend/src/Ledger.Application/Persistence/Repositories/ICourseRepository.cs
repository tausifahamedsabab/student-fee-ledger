using Ledger.Domain.Entities;

namespace Ledger.Application.Persistence.Repositories;

public interface ICourseRepository
{
    Task<Course?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddAsync(Course course, CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<Course> Items, int TotalCount)> ListAsync(
        Guid? branchId,
        bool? activeOnly,
        int skip,
        int take,
        CancellationToken cancellationToken = default);
}
