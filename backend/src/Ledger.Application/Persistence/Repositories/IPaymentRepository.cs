using Ledger.Domain.Entities;

namespace Ledger.Application.Persistence.Repositories;

public interface IPaymentRepository
{
    /// <returns>The payment including its reversal (if any), or null if not found.</returns>
    Task<Payment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddAsync(Payment payment, CancellationToken cancellationToken = default);

    Task AddReversalAsync(PaymentReversal reversal, CancellationToken cancellationToken = default);

    /// <returns>Payments of an enrollment including reversals, newest first.</returns>
    Task<IReadOnlyList<Payment>> ListByEnrollmentAsync(Guid enrollmentId, CancellationToken cancellationToken = default);

    /// <returns>Sum of posted payments minus their reversals, in whole Taka.</returns>
    Task<long> GetNetPaidAmountAsync(Guid enrollmentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Payments of a branch whose PaidAtUtc falls in the half-open UTC range
    /// [fromUtcInclusive, toUtcExclusive), including reversals, oldest first.
    /// The caller converts the Asia/Dhaka business day to this UTC range.
    /// </summary>
    Task<IReadOnlyList<Payment>> GetByBranchAndPaidAtUtcRangeAsync(
        Guid branchId,
        DateTimeOffset fromUtcInclusive,
        DateTimeOffset toUtcExclusive,
        CancellationToken cancellationToken = default);
}
