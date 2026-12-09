using Ledger.Domain.Common;

namespace Ledger.Domain.Entities;

/// <summary>
/// Per-branch receipt counter backing gapless receipt numbering.
/// The authoritative allocation happens in PostgreSQL with a single atomic
/// <c>UPDATE ... SET last_receipt_number = last_receipt_number + 1 ... RETURNING</c>
/// executed inside the same transaction as the payment insert (see
/// Ledger.Infrastructure / IReceiptNumberAllocator) — so a rolled-back
/// insert also rolls back the counter and no number is ever burned.
/// A PostgreSQL-generated value must never be used for this. This class mirrors
/// the same increment rule for domain-level reasoning and unit tests.
/// BranchId is both the primary key and the foreign key to Branch.
/// </summary>
public class BranchReceiptCounter
{
    public Guid BranchId { get; private set; }

    public long LastReceiptNumber { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public virtual Branch Branch { get; private set; } = null!;

    private BranchReceiptCounter()
    {
    }

    public BranchReceiptCounter(
        Guid branchId,
        long lastReceiptNumber = 0,
        DateTimeOffset? createdAtUtc = null,
        DateTimeOffset? updatedAtUtc = null)
    {
        BranchId = Guard.RequireNotEmptyGuid(branchId, nameof(branchId));
        Guard.RequireGreaterThanOrEqualToZero(lastReceiptNumber, nameof(lastReceiptNumber));
        LastReceiptNumber = lastReceiptNumber;
        // EF materialization supplies both timestamps; a fresh counter
        // defaults to the earliest UTC instant only when not provided by
        // the caller, who is expected to pass the current UTC time.
        CreatedAtUtc = createdAtUtc is null
            ? DateTimeOffset.UnixEpoch
            : Guard.RequireUtc(createdAtUtc.Value, nameof(createdAtUtc));
        UpdatedAtUtc = updatedAtUtc is null
            ? CreatedAtUtc
            : Guard.RequireUtc(updatedAtUtc.Value, nameof(updatedAtUtc));
    }

    public static BranchReceiptCounter Create(Guid branchId, DateTimeOffset createdAtUtc)
        => new(branchId, 0, createdAtUtc, createdAtUtc);

    /// <summary>Returns the next receipt number (1 for a fresh counter).</summary>
    public long AllocateNext()
    {
        LastReceiptNumber = checked(LastReceiptNumber + 1);
        return LastReceiptNumber;
    }
}
