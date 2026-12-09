using Ledger.Domain.Entities;

namespace Ledger.Application.Payments;

public sealed record RecordPaymentRequest(
    Guid StudentId,
    Guid BranchId,
    long Amount,
    string IdempotencyKey,
    DateTimeOffset? ReceivedAtUtc = null);

/// <summary>
/// Outcome of a payment collection: the payment (with receipt number),
/// whether it was newly created (<see cref="IsNew"/> is false when the
/// idempotency key replayed an earlier payment), and the student's
/// updated money state after this payment (totalPaid excludes reversed
/// payments; due = total payable − totalPaid).
/// </summary>
public sealed record RecordPaymentResult(
    Payment Payment,
    bool IsNew,
    Student Student,
    Branch Branch,
    long TotalPaid,
    long DueAmount);

public sealed record ReversePaymentRequest(
    Guid PaymentId,
    string Reason,
    string IdempotencyKey);

/// <summary>
/// Outcome of a reversal: the reversal record, whether it was newly
/// created (<see cref="IsNew"/> is false on idempotent replay), and the
/// student's updated money state after the reversal (totalPaid excludes
/// reversed payments; due = total payable − totalPaid).
/// </summary>
public sealed record ReversePaymentResult(
    PaymentReversal Reversal,
    bool IsNew,
    Guid StudentId,
    long TotalPaid,
    long DueAmount);

public interface IPaymentService
{
    /// <summary>
    /// Records a payment atomically: locks the student row, validates the
    /// amount against the calculated due (total_payable − net paid),
    /// allocates the next gapless receipt number from the branch counter,
    /// and inserts — all in one PostgreSQL transaction. Replaying the same
    /// idempotency key with the same payload returns the original payment.
    /// </summary>
    Task<RecordPaymentResult> RecordPaymentAsync(RecordPaymentRequest request, CancellationToken cancellationToken = default);

    /// <summary>Creates the single full reversal for a payment (immutable original).</summary>
    Task<ReversePaymentResult> ReversePaymentAsync(ReversePaymentRequest request, CancellationToken cancellationToken = default);

    /// <returns>The payment including its reversal (if any).</returns>
    Task<Payment> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <returns>Payments of a student (including reversals), newest first.</returns>
    Task<IReadOnlyList<Payment>> ListByStudentAsync(Guid studentId, CancellationToken cancellationToken = default);
}
