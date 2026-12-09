using Ledger.Domain.Common;

namespace Ledger.Domain.Entities;

/// <summary>
/// Full reversal of a payment — the only permitted correction to a payment.
/// Immutable like <see cref="Payment"/> itself, and unique per payment
/// (a payment can be reversed at most once; this is also enforced by a
/// unique index on PaymentId in the database).
/// </summary>
public class PaymentReversal : Entity
{
    public Guid PaymentId { get; private set; }

    /// <summary>Reversed amount in whole Taka; always equals the payment amount.</summary>
    public long Amount { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    public string ReversedBy { get; private set; } = string.Empty;

    public DateTimeOffset ReversedAtUtc { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public virtual Payment Payment { get; private set; } = null!;

    private PaymentReversal()
    {
    }

    public PaymentReversal(
        Guid id,
        Guid paymentId,
        long amount,
        string reason,
        string reversedBy,
        DateTimeOffset reversedAtUtc,
        DateTimeOffset? createdAtUtc = null)
        : base(id)
    {
        PaymentId = Guard.RequireNotEmptyGuid(paymentId, nameof(paymentId));
        Guard.RequireGreaterThanZero(amount, nameof(amount));
        Amount = amount;
        Reason = Guard.RequireRequiredString(reason, nameof(reason), 1000);
        ReversedBy = Guard.RequireRequiredString(reversedBy, nameof(reversedBy), 200);
        Guard.RequireUtc(reversedAtUtc, nameof(reversedAtUtc));
        ReversedAtUtc = reversedAtUtc;
        CreatedAtUtc = createdAtUtc is null
            ? reversedAtUtc
            : Guard.RequireUtc(createdAtUtc.Value, nameof(createdAtUtc));
    }

    /// <summary>
    /// Creates a full reversal for <paramref name="payment"/>. Throws if the
    /// payment has already been reversed.
    /// </summary>
    public static PaymentReversal CreateForPayment(
        Payment payment,
        string reason,
        string reversedBy,
        DateTimeOffset reversedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(payment);
        if (payment.IsReversed)
        {
            throw new DomainException("This payment has already been reversed.");
        }

        var reversal = new PaymentReversal(
            Guid.NewGuid(),
            payment.Id,
            payment.Amount,
            reason,
            reversedBy,
            reversedAtUtc);
        payment.AttachReversal(reversal);
        return reversal;
    }
}
