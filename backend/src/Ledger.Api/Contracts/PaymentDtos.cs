using System.ComponentModel.DataAnnotations;
using Ledger.Domain.Entities;
using Ledger.Domain.Enums;

namespace Ledger.Api.Contracts;

public sealed record CreatePaymentRequest(
    [Required] Guid EnrollmentId,
    [Required] Guid BranchId,
    // Whole Taka (long), enforced > 0 by the application/domain layer.
    long Amount,
    [Required] PaymentMethod Method,
    [Required, MaxLength(200)] string ReceivedBy,
    [MaxLength(1000)] string? Notes = null,
    DateTimeOffset? PaidAtUtc = null);

public sealed record CreateReversalRequest(
    [Required, MaxLength(1000)] string Reason,
    [Required, MaxLength(200)] string ReversedBy);

public sealed record PaymentReversalResponse(
    Guid Id,
    Guid PaymentId,
    long Amount,
    string Reason,
    string ReversedBy,
    DateTimeOffset ReversedAtUtc,
    DateTimeOffset CreatedAtUtc)
{
    public static PaymentReversalResponse From(PaymentReversal reversal)
        => new(
            reversal.Id,
            reversal.PaymentId,
            reversal.Amount,
            reversal.Reason,
            reversal.ReversedBy,
            reversal.ReversedAtUtc,
            reversal.CreatedAtUtc);
}

public sealed record PaymentResponse(
    Guid Id,
    Guid BranchId,
    Guid EnrollmentId,
    long ReceiptNumber,
    long Amount,
    PaymentMethod Method,
    DateTimeOffset PaidAtUtc,
    string ReceivedBy,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    bool IsReversed,
    PaymentReversalResponse? Reversal)
{
    public static PaymentResponse From(Payment payment)
        => new(
            payment.Id,
            payment.BranchId,
            payment.EnrollmentId,
            payment.ReceiptNumber,
            payment.Amount,
            payment.Method,
            payment.PaidAtUtc,
            payment.ReceivedBy,
            payment.Notes,
            payment.CreatedAtUtc,
            payment.IsReversed,
            payment.Reversal is null ? null : PaymentReversalResponse.From(payment.Reversal));
}
