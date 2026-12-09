using Ledger.Domain.Entities;

namespace Ledger.Application.Reports;

/// <summary>
/// One reversal in the daily report: reversals are attributed to the day
/// they were made (reversed_at) and to the original payment's branch,
/// regardless of when the payment was received.
/// </summary>
public sealed record DailyReversalItem(
    Guid ReversalId,
    Guid PaymentId,
    string ReceiptNo,
    string Reason,
    DateTimeOffset ReversedAtUtc,
    long Amount,
    Guid StudentId,
    string StudentName);

/// <summary>
/// Daily collection for one branch on one Asia/Dhaka business day.
/// <see cref="TotalCollectedAmount"/> is the gross sum of payments
/// received that day; <see cref="TotalReversedAmount"/> is the sum of
/// reversals made that day (by reversed_at, original payment's branch);
/// <see cref="NetAmount"/> is their difference (may be negative).
/// <see cref="PostedCount"/>/<see cref="ReversedAmount"/> are retained
/// for backward compatibility (posted = received that day and not
/// reversed; ReversedAmount mirrors TotalReversedAmount).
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
    IReadOnlyList<Payment> Payments,
    long TotalReversedAmount,
    long NetAmount,
    int ReceiptCount,
    IReadOnlyList<DailyReversalItem> Reversals);

public interface IDailyCollectionService
{
    Task<DailyCollectionResult> GetAsync(Guid branchId, DateOnly dhakaDate, CancellationToken cancellationToken = default);
}
