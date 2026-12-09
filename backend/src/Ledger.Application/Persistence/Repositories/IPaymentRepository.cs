using Ledger.Application.Reports;
using Ledger.Application.Students;
using Ledger.Domain.Entities;

namespace Ledger.Application.Persistence.Repositories;

public interface IPaymentRepository
{
    /// <returns>The payment including its reversal (if any), or null if not found.</returns>
    Task<Payment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <returns>The payment with this idempotency key (incl. reversal), or null.</returns>
    Task<Payment?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default);

    /// <returns>The reversal with this idempotency key, or null.</returns>
    Task<PaymentReversal?> GetReversalByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default);

    /// <returns>The (single) reversal of a payment, or null. Read fresh from
    /// the database (untracked) so post-lock re-reads see committed winners.</returns>
    Task<PaymentReversal?> GetByPaymentIdAsync(Guid paymentId, CancellationToken cancellationToken = default);

    Task AddAsync(Payment payment, CancellationToken cancellationToken = default);

    Task AddReversalAsync(PaymentReversal reversal, CancellationToken cancellationToken = default);

    /// <returns>Payments of a student including reversals, newest first.</returns>
    Task<IReadOnlyList<Payment>> ListByStudentAsync(Guid studentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Payment history rows for a student (branch name and reversal info
    /// projected in SQL), ordered by received_at descending, then id
    /// descending. Reversed payments are included.
    /// </summary>
    Task<IReadOnlyList<PaymentHistoryItem>> ListHistoryByStudentAsync(Guid studentId, CancellationToken cancellationToken = default);

    /// <returns>SUM of non-reversed payment amounts for the student, whole Taka.</returns>
    Task<long> GetNetPaidAmountByStudentAsync(Guid studentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Payments of a branch whose ReceivedAtUtc falls in the half-open UTC
    /// range [fromUtcInclusive, toUtcExclusive), including reversals,
    /// oldest first. The caller converts the Asia/Dhaka day to this range.
    /// </summary>
    Task<IReadOnlyList<Payment>> GetByBranchAndReceivedAtUtcRangeAsync(
        Guid branchId,
        DateTimeOffset fromUtcInclusive,
        DateTimeOffset toUtcExclusive,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reversals made in the half-open UTC range whose ORIGINAL payment
    /// belongs to the branch, projected with receipt/student info.
    /// Filtering is by reversed_at (not the payment's received_at).
    /// </summary>
    Task<IReadOnlyList<DailyReversalItem>> GetReversalsByBranchAndReversedAtRangeAsync(
        Guid branchId,
        DateTimeOffset fromUtcInclusive,
        DateTimeOffset toUtcExclusive,
        CancellationToken cancellationToken = default);
}
