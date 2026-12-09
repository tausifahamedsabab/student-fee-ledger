using Ledger.Domain.Entities;
using Ledger.Domain.Enums;

namespace Ledger.Application.Reports;

public sealed record DailyCollectionMethodTotal(PaymentMethod Method, long Amount, int Count);

/// <summary>
/// Daily collection for one branch on one Asia/Dhaka business day.
/// Totals count posted (non-reversed) payments only; reversed payments are
/// reported separately and never inflate the collected amount.
/// </summary>
public sealed record DailyCollectionResult(
    Guid BranchId,
    DateOnly Date,
    DateTimeOffset FromUtcInclusive,
    DateTimeOffset ToUtcExclusive,
    long TotalCollectedAmount,
    int PostedCount,
    int ReversedCount,
    long ReversedAmount,
    IReadOnlyList<DailyCollectionMethodTotal> ByMethod,
    IReadOnlyList<Payment> Payments);

public interface IDailyCollectionService
{
    Task<DailyCollectionResult> GetAsync(Guid branchId, DateOnly dhakaDate, CancellationToken cancellationToken = default);
}
