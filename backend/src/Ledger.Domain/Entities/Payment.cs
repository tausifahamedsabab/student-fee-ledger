using Ledger.Domain.Common;

namespace Ledger.Domain.Entities;

/// <summary>
/// Required schema: payments(id, student_id, branch_id, receipt_no
/// CHAR(10) UNIQUE, amount BIGINT, received_at TIMESTAMPTZ, created_at,
/// idempotency_key UNIQUE). Receipt numbers are gapless per branch: the
/// branch prefix (3-char code) plus the zero-padded counter value (7
/// digits) yields the 10-character receipt_no, allocated atomically with
/// the insert (see BranchReceiptCounter) — never from a sequence.
/// Payments are immutable: no mutators, no public setters; corrections
/// are full <see cref="PaymentReversal"/> records only.
/// </summary>
public class Payment : Entity
{
    /// <summary>Receipt number length: 3-char branch code + 7-digit sequence.</summary>
    public const int ReceiptNumberLength = 10;

    public Guid StudentId { get; private set; }

    public Guid BranchId { get; private set; }

    /// <summary>Gapless per branch, globally unique. Exactly 10 characters.</summary>
    public string ReceiptNo { get; private set; } = string.Empty;

    /// <summary>Amount in whole Taka.</summary>
    public long Amount { get; private set; }

    public DateTimeOffset ReceivedAtUtc { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    /// <summary>Client-supplied idempotency key; unique in the database.</summary>
    public string IdempotencyKey { get; private set; } = string.Empty;

    public virtual Student Student { get; private set; } = null!;

    public virtual Branch Branch { get; private set; } = null!;

    public virtual PaymentReversal? Reversal { get; private set; }

    public bool IsReversed => Reversal is not null;

    private Payment()
    {
    }

    public Payment(
        Guid id,
        Guid studentId,
        Guid branchId,
        string receiptNo,
        long amount,
        DateTimeOffset receivedAtUtc,
        string idempotencyKey,
        DateTimeOffset? createdAtUtc = null)
        : base(id)
    {
        StudentId = Guard.RequireNotEmptyGuid(studentId, nameof(studentId));
        BranchId = Guard.RequireNotEmptyGuid(branchId, nameof(branchId));
        ReceiptNo = Guard.RequireFixedLengthString(receiptNo, nameof(receiptNo), ReceiptNumberLength);
        Guard.RequireGreaterThanZero(amount, nameof(amount));
        Amount = amount;
        ReceivedAtUtc = Guard.RequireUtc(receivedAtUtc, nameof(receivedAtUtc));
        IdempotencyKey = Guard.RequireRequiredString(idempotencyKey, nameof(idempotencyKey), 100);
        CreatedAtUtc = createdAtUtc is null
            ? receivedAtUtc
            : Guard.RequireUtc(createdAtUtc.Value, nameof(createdAtUtc));
    }

    /// <summary>Formats a branch code + counter value as a 10-char receipt number, e.g. "DHK0000041".</summary>
    public static string FormatReceiptNo(string branchCode, long sequenceNumber)
    {
        var code = Guard.RequireFixedLengthString(branchCode, nameof(branchCode), 3).ToUpperInvariant();
        if (!code.All(ch => ch is >= '0' and <= '9'))
        {
            throw new ArgumentException("Branch code must contain exactly 3 numeric digits.", nameof(branchCode));
        }
        if (sequenceNumber <= 0 || sequenceNumber > 9_999_999L)
        {
            throw new DomainException("Receipt sequence is out of range for a 10-character receipt number.");
        }

        return $"{code}{sequenceNumber:D7}";
    }

    internal void AttachReversal(PaymentReversal reversal)
    {
        ArgumentNullException.ThrowIfNull(reversal);
        if (Reversal is not null)
        {
            throw new PaymentAlreadyReversedException("This payment has already been reversed.");
        }

        if (reversal.PaymentId != Id)
        {
            throw new DomainException("Reversal does not belong to this payment.");
        }

        Reversal = reversal;
    }
}
