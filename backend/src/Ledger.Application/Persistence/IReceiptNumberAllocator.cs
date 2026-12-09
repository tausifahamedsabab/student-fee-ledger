namespace Ledger.Application.Persistence;

/// <summary>
/// Allocates the next gapless receipt number for a branch.
///
/// Contract: implementations MUST run an atomic
/// <c>UPDATE branch_receipt_counters SET last_receipt_number = last_receipt_number + 1 WHERE branch_id = @branchId RETURNING last_receipt_number</c>
/// on the same database connection and inside the same transaction as the
/// subsequent payment insert (opened via
/// <see cref="Ledger.Application.Common.Interfaces.IUnitOfWork.ExecuteInTransactionAsync{T}"/>).
/// A rolled-back insert therefore also rolls back the counter increment,
/// keeping numbers gapless. PostgreSQL-generated values must never be used here,
/// and correctness must come from PostgreSQL itself, never from Redis.
/// </summary>
public interface IReceiptNumberAllocator
{
    Task<long> AllocateNextAsync(Guid branchId, CancellationToken cancellationToken = default);
}
