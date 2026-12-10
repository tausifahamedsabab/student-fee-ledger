using Ledger.Domain.Common;

namespace Ledger.Domain.Entities;

/// <summary>
/// Required schema: payment_reversals(id, payment_id UNIQUE, reason,
/// reversed_at TIMESTAMPTZ, idempotency_key UNIQUE). Full reversal only —
/// the reversed amount is always the original payment's amount (derived,
/// not stored). A payment can be reversed at most once (domain guard +
/// unique indexes in the database). Immutable like Payment itself.
/// </summary>
public class PaymentReversal : Entity
{
    public Guid PaymentId { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    public DateTimeOffset ReversedAtUtc { get; private set; }

    /// <summary>Client-supplied idempotency key; unique in the database.</summary>
    public string IdempotencyKey { get; private set; } = string.Empty;

    public virtual Payment Payment { get; private set; } = null!;

    private PaymentReversal()
    {
    }

    public PaymentReversal(
        Guid id,
        Guid paymentId,
        string reason,
        string idempotencyKey,
        DateTimeOffset reversedAtUtc)
        : base(id)
    {
        PaymentId = Guard.RequireNotEmptyGuid(paymentId, nameof(paymentId));
        Reason = Guard.RequireRequiredString(reason, nameof(reason), 1000);
        IdempotencyKey = Guard.RequireRequiredString(idempotencyKey, nameof(idempotencyKey), 100);
        ReversedAtUtc = Guard.RequireUtc(reversedAtUtc, nameof(reversedAtUtc));
    }

    /// <summary>
    /// Creates the (single, full) reversal for <paramref name="payment"/>.
    /// Throws if the payment has already been reversed.
    /// </summary>
    public static PaymentReversal CreateForPayment(
        Payment payment,
        string reason,
        string idempotencyKey,
        DateTimeOffset reversedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(payment);
        if (payment.IsReversed)
        {
            throw new PaymentAlreadyReversedException("This payment has already been reversed.");
        }

        var reversal = new PaymentReversal(
            Guid.NewGuid(),
            payment.Id,
            reason,
            idempotencyKey,
            reversedAtUtc);
        payment.AttachReversal(reversal);
        reversal.Payment = payment;
        return reversal;
    }
}
