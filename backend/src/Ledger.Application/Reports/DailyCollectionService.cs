using Ledger.Application.Common.Exceptions;
using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Services;

namespace Ledger.Application.Reports;

public sealed class DailyCollectionService : IDailyCollectionService
{
    private readonly IBranchRepository _branches;
    private readonly IPaymentRepository _payments;

    public DailyCollectionService(IBranchRepository branches, IPaymentRepository payments)
    {
        _branches = branches ?? throw new ArgumentNullException(nameof(branches));
        _payments = payments ?? throw new ArgumentNullException(nameof(payments));
    }

    public async Task<DailyCollectionResult> GetAsync(
        Guid branchId,
        DateOnly dhakaDate,
        CancellationToken cancellationToken = default)
    {
        if (branchId == Guid.Empty)
        {
            throw ValidationException.Single("branchId", "BranchId is required.");
        }

        if (await _branches.GetByIdAsync(branchId, cancellationToken) is null)
        {
            throw new NotFoundException("Branch", branchId);
        }

        // Business day in Asia/Dhaka -> half-open UTC range
        // [Dhaka midnight, next Dhaka midnight). The same range filters
        // payments by received_at and reversals by reversed_at.
        var fromUtc = DhakaDay.StartOfDayUtc(dhakaDate);
        var toUtcExclusive = DhakaDay.EndOfDayUtcExclusive(dhakaDate);

        var payments = await _payments.GetByBranchAndReceivedAtUtcRangeAsync(
            branchId, fromUtc, toUtcExclusive, cancellationToken);
        var reversals = await _payments.GetReversalsByBranchAndReversedAtRangeAsync(
            branchId, fromUtc, toUtcExclusive, cancellationToken);

        var posted = payments.Where(p => !p.IsReversed).ToList();

        var totalCollected = payments.Sum(p => p.Amount);
        var totalReversed = reversals.Sum(r => r.Amount);

        return new DailyCollectionResult(
            branchId,
            dhakaDate,
            fromUtc,
            toUtcExclusive,
            TotalCollectedAmount: totalCollected,
            PostedCount: posted.Count,
            ReversedCount: reversals.Count,
            ReversedAmount: totalReversed,
            Payments: payments,
            TotalReversedAmount: totalReversed,
            NetAmount: checked(totalCollected - totalReversed),
            ReceiptCount: payments.Count,
            Reversals: reversals);
    }
}
