using System.ComponentModel.DataAnnotations;
using Ledger.Domain.Entities;

namespace Ledger.Api.Contracts;

public sealed record CreatePaymentRequest(
    [Required] Guid StudentId,
    [Required] Guid BranchId,
    // Whole Taka (long), enforced > 0 and <= outstanding due by the service.
    long Amount,
    [Required, MaxLength(100)] string IdempotencyKey,
    DateTimeOffset? ReceivedAtUtc = null);

public sealed record CreateReversalRequest(
    [Required, MaxLength(1000)] string Reason,
    [Required, MaxLength(100)] string IdempotencyKey);

public sealed record PaymentReversalResponse(
    Guid Id,
    Guid PaymentId,
    string Reason,
    DateTimeOffset ReversedAtUtc,
    string IdempotencyKey)
{
    public static PaymentReversalResponse From(PaymentReversal reversal)
        => new(
            reversal.Id,
            reversal.PaymentId,
            reversal.Reason,
            reversal.ReversedAtUtc,
            reversal.IdempotencyKey);
}

public sealed record PaymentResponse(
    Guid Id,
    Guid StudentId,
    Guid BranchId,
    string ReceiptNo,
    long Amount,
    DateTimeOffset ReceivedAtUtc,
    DateTimeOffset CreatedAtUtc,
    string IdempotencyKey,
    bool IsReversed,
    PaymentReversalResponse? Reversal)
{
    public static PaymentResponse From(Payment payment)
        => new(
            payment.Id,
            payment.StudentId,
            payment.BranchId,
            payment.ReceiptNo,
            payment.Amount,
            payment.ReceivedAtUtc,
            payment.CreatedAtUtc,
            payment.IdempotencyKey,
            payment.IsReversed,
            payment.Reversal is null ? null : PaymentReversalResponse.From(payment.Reversal));
}
