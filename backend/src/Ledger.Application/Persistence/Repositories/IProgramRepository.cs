using Ledger.Domain.Entities;

namespace Ledger.Application.Persistence.Repositories;

public interface IProgramRepository
{
    Task<Program?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddAsync(Program program, CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<Program> Items, int TotalCount)> ListAsync(
        int skip,
        int take,
        CancellationToken cancellationToken = default);
}
