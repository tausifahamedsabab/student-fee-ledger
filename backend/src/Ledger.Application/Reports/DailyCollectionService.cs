using Ledger.Application.Common.Exceptions;
using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Entities;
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
        // [Dhaka midnight, next Dhaka midnight). DhakaDay uses the real
        // Asia/Dhaka zone (fixed UTC+6, no DST), never the server timezone.
        var fromUtc = DhakaDay.StartOfDayUtc(dhakaDate);
        var toUtcExclusive = DhakaDay.EndOfDayUtcExclusive(dhakaDate);

        var payments = await _payments.GetByBranchAndPaidAtUtcRangeAsync(
            branchId, fromUtc, toUtcExclusive, cancellationToken);

        var posted = payments.Where(p => !p.IsReversed).ToList();
        var reversed = payments.Where(p => p.IsReversed).ToList();

        var byMethod = posted
            .GroupBy(p => p.Method)
            .Select(g => new DailyCollectionMethodTotal(
                g.Key,
                g.Sum(p => p.Amount),
                g.Count()))
            .OrderBy(m => m.Method)
            .ToList();

        return new DailyCollectionResult(
            branchId,
            dhakaDate,
            fromUtc,
            toUtcExclusive,
            posted.Sum(p => p.Amount),
            posted.Count,
            reversed.Count,
            reversed.Sum(p => p.Amount),
            byMethod,
            payments);
    }
}
