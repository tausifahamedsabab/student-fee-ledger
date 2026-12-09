using Ledger.Domain.Common;

namespace Ledger.Domain.Entities;

/// <summary>
/// Required schema: branch_receipt_counters(branch_id PRIMARY KEY,
/// last_number BIGINT). The authoritative allocation happens in PostgreSQL
/// with a single atomic
/// <c>UPDATE … SET last_number = last_number + 1 … RETURNING last_number</c>
/// inside the same transaction as the payment insert (see
/// Ledger.Infrastructure / ReceiptNumberAllocator), so a rolled-back insert
/// also rolls back the counter and no number is ever burned. A PostgreSQL
/// sequence must never be used. This class mirrors the increment rule for
/// domain-level reasoning and unit tests.
/// </summary>
public class BranchReceiptCounter
{
    public Guid BranchId { get; private set; }

    public long LastNumber { get; private set; }

    public virtual Branch Branch { get; private set; } = null!;

    private BranchReceiptCounter()
    {
    }

    public BranchReceiptCounter(Guid branchId, long lastNumber = 0)
    {
        BranchId = Guard.RequireNotEmptyGuid(branchId, nameof(branchId));
        Guard.RequireGreaterThanOrEqualToZero(lastNumber, nameof(lastNumber));
        LastNumber = lastNumber;
    }

    public static BranchReceiptCounter Create(Guid branchId)
        => new(branchId, 0);

    /// <summary>Returns the next receipt sequence number (1 for a fresh counter).</summary>
    public long AllocateNext()
    {
        LastNumber = checked(LastNumber + 1);
        return LastNumber;
    }
}
