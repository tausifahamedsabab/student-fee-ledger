using Ledger.Domain.Entities;

namespace Ledger.Application.Persistence.Repositories;

public interface IBranchRepository
{
    Task<Branch?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddAsync(Branch branch, CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<Branch> Items, int TotalCount)> ListAsync(
        bool activeOnly,
        int skip,
        int take,
        CancellationToken cancellationToken = default);
}
