using System.ComponentModel.DataAnnotations;
using Ledger.Application.Payments;
using Ledger.Domain.Entities;

namespace Ledger.Api.Contracts;

public sealed record CreatePaymentRequest(
    [Required] Guid StudentId,
    [Required] Guid BranchId,
    // Whole Taka (long), enforced > 0 and <= outstanding due by the service.
    long Amount,
    [MaxLength(100)] string? IdempotencyKey = null,
    DateTimeOffset? ReceivedAtUtc = null,
    DateTimeOffset? ReceivedAt = null);

/// <summary>
/// Reversal body. The idempotency key is normally sent as the
/// `Idempotency-Key` HTTP header (a UUID); the body field remains as a
/// backward-compatible fallback and is ignored when the header is present.
/// </summary>
public sealed record CreateReversalRequest(
    [Required, MaxLength(1000)] string Reason,
    [MaxLength(100)] string? IdempotencyKey = null);

/// <summary>
/// Reversal record plus the student's updated money state on collection
/// responses (`StudentId`/`TotalPaid`/`Due`; plain nested reads leave the
/// money fields null).
/// </summary>
public sealed record PaymentReversalResponse(
    Guid Id,
    Guid PaymentId,
    string Reason,
    DateTimeOffset ReversedAtUtc,
    string IdempotencyKey,
    Guid StudentId = default,
    long? TotalPaid = null,
    long? Due = null,
    DateTimeOffset ReceivedAt = default)
{
    public static PaymentReversalResponse From(PaymentReversal reversal)
        => new(
            reversal.Id,
            reversal.PaymentId,
            reversal.Reason,
            reversal.ReversedAtUtc,
            reversal.IdempotencyKey,
            reversal.Payment?.StudentId ?? Guid.Empty);

    public static PaymentReversalResponse From(ReversePaymentResult result)
        => new(
            result.Reversal.Id,
            result.Reversal.PaymentId,
            result.Reversal.Reason,
            result.Reversal.ReversedAtUtc,
            result.Reversal.IdempotencyKey,
            result.StudentId,
            result.TotalPaid,
            result.DueAmount);
}

/// <summary>Student snapshot included in collection responses.</summary>
public sealed record PaymentStudentResponse(Guid Id, string Name, string Mobile);

/// <summary>Branch snapshot included in collection responses.</summary>
public sealed record PaymentBranchResponse(Guid Id, string Name, string Code);

/// <summary>
/// Payment record. On collection responses (POST /api/payments) `Student`,
/// `Branch`, `TotalPaid`, and `Due` carry the updated money state after
/// this payment; on plain reads they are null.
/// </summary>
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
    PaymentReversalResponse? Reversal,
    PaymentStudentResponse? Student = null,
    PaymentBranchResponse? Branch = null,
    long? TotalPaid = null,
    long? Due = null,
    DateTimeOffset ReceivedAt = default)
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
            payment.Reversal is null ? null : PaymentReversalResponse.From(payment.Reversal),
            ReceivedAt: payment.ReceivedAtUtc);

    public static PaymentResponse From(RecordPaymentResult result)
    {
        var response = From(result.Payment);
        return response with
        {
            Student = new PaymentStudentResponse(
                result.Student.Id, result.Student.Name, result.Student.Mobile),
            Branch = new PaymentBranchResponse(
                result.Branch.Id, result.Branch.Name, result.Branch.Code),
            TotalPaid = result.TotalPaid,
            Due = result.DueAmount,
        };
    }
}
