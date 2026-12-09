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
        // [Dhaka midnight, next Dhaka midnight) over received_at.
        var fromUtc = DhakaDay.StartOfDayUtc(dhakaDate);
        var toUtcExclusive = DhakaDay.EndOfDayUtcExclusive(dhakaDate);

        var payments = await _payments.GetByBranchAndReceivedAtUtcRangeAsync(
            branchId, fromUtc, toUtcExclusive, cancellationToken);

        var posted = payments.Where(p => !p.IsReversed).ToList();
        var reversed = payments.Where(p => p.IsReversed).ToList();

        return new DailyCollectionResult(
            branchId,
            dhakaDate,
            fromUtc,
            toUtcExclusive,
            posted.Sum(p => p.Amount),
            posted.Count,
            reversed.Count,
            reversed.Sum(p => p.Amount),
            payments);
    }
}
