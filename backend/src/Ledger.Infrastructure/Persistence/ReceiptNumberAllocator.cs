using Ledger.Application.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Ledger.Infrastructure.Persistence;

/// <summary>
/// Gapless per-branch receipt numbers via a single atomic UPDATE on the
/// branch_receipt_counters table, executed on the DbContext connection
/// inside the caller's transaction (see UnitOfWork). PostgreSQL takes a
/// row lock for the UPDATE, serializing concurrent allocators across app
/// instances; if the surrounding transaction rolls back (e.g. the payment
/// insert fails), the counter increment rolls back with it, so no receipt
/// number is ever burned. No PostgreSQL-generated value is used anywhere.
/// </summary>
public sealed class ReceiptNumberAllocator : IReceiptNumberAllocator
{
    private readonly LedgerDbContext _context;

    public ReceiptNumberAllocator(LedgerDbContext context)
    {
        _context = context;
    }

    public async Task<long> AllocateNextAsync(Guid branchId, CancellationToken cancellationToken = default)
    {
        if (branchId == Guid.Empty)
        {
            throw new ArgumentException("A non-empty branch id is required.", nameof(branchId));
        }

        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "Receipt numbers must be allocated inside a transaction started via IUnitOfWork.ExecuteInTransactionAsync.");
        }

        var receiptNumbers = await _context.Database
            .SqlQueryRaw<long>(
                "UPDATE branch_receipt_counters " +
                "SET last_receipt_number = last_receipt_number + 1, updated_at_utc = now() " +
                "WHERE branch_id = {0} " +
                "RETURNING last_receipt_number AS value;",
                branchId)
            .ToListAsync(cancellationToken);

        if (receiptNumbers.Count != 1)
        {
            throw new InvalidOperationException(
                $"Receipt counter for branch '{branchId}' was not found. " +
                "Create a BranchReceiptCounter row when the branch is created.");
        }

        return receiptNumbers[0];
    }
}
