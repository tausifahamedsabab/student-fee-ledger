using Ledger.Domain.Entities;

namespace Ledger.Application.Persistence.Repositories;

/// <summary>
/// Persistence for the per-branch receipt counter. Counters are created
/// together with their branch (same transaction) and their value is only
/// ever advanced by the transactional allocator — never by a sequence.
/// </summary>
public interface IBranchReceiptCounterRepository
{
    Task<BranchReceiptCounter?> GetByBranchIdAsync(Guid branchId, CancellationToken cancellationToken = default);

    Task AddAsync(BranchReceiptCounter counter, CancellationToken cancellationToken = default);
}
