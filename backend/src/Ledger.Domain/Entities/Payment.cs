using Ledger.Domain.Common;
using Ledger.Domain.Enums;

namespace Ledger.Domain.Entities;

/// <summary>
/// An immutable payment record. Payments are never updated or deleted:
/// corrections happen exclusively through <see cref="PaymentReversal"/>.
/// There are deliberately no mutator methods and no public setters.
/// <see cref="ReceiptNumber"/> is assigned by the transactional branch
/// counter (see BranchReceiptCounter) inside the same database transaction
/// as the insert — never from a PostgreSQL-generated value.
/// </summary>
public class Payment : Entity
{
    public Guid BranchId { get; private set; }

    public Guid EnrollmentId { get; private set; }

    /// <summary>Gapless receipt number, unique per branch.</summary>
    public long ReceiptNumber { get; private set; }

    /// <summary>Amount in whole Taka.</summary>
    public long Amount { get; private set; }

    public PaymentMethod Method { get; private set; }

    public DateTimeOffset PaidAtUtc { get; private set; }

    public string ReceivedBy { get; private set; } = string.Empty;

    public string? Notes { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public virtual Branch Branch { get; private set; } = null!;

    public virtual Enrollment Enrollment { get; private set; } = null!;

    public virtual PaymentReversal? Reversal { get; private set; }

    public bool IsReversed => Reversal is not null;

    private Payment()
    {
    }

    public Payment(
        Guid id,
        Guid branchId,
        Guid enrollmentId,
        long receiptNumber,
        long amount,
        PaymentMethod method,
        DateTimeOffset paidAtUtc,
        string receivedBy,
        string? notes = null,
        DateTimeOffset? createdAtUtc = null)
        : base(id)
    {
        BranchId = Guard.RequireNotEmptyGuid(branchId, nameof(branchId));
        EnrollmentId = Guard.RequireNotEmptyGuid(enrollmentId, nameof(enrollmentId));
        Guard.RequireGreaterThanZero(receiptNumber, nameof(receiptNumber));
        ReceiptNumber = receiptNumber;
        Guard.RequireGreaterThanZero(amount, nameof(amount));
        Amount = amount;
        if (!Enum.IsDefined(method))
        {
            throw new ArgumentOutOfRangeException(nameof(method), method, "Unknown payment method.");
        }

        Method = method;
        Guard.RequireUtc(paidAtUtc, nameof(paidAtUtc));
        PaidAtUtc = paidAtUtc;
        ReceivedBy = Guard.RequireRequiredString(receivedBy, nameof(receivedBy), 200);
        Notes = Guard.OptionalString(notes, nameof(notes), 1000);
        CreatedAtUtc = createdAtUtc is null
            ? paidAtUtc
            : Guard.RequireUtc(createdAtUtc.Value, nameof(createdAtUtc));
    }

    internal void AttachReversal(PaymentReversal reversal)
    {
        ArgumentNullException.ThrowIfNull(reversal);
        if (Reversal is not null)
        {
            throw new DomainException("This payment has already been reversed.");
        }

        if (reversal.PaymentId != Id)
        {
            throw new DomainException("Reversal does not belong to this payment.");
        }

        Reversal = reversal;
    }
}
