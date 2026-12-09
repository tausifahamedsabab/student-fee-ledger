using Ledger.Application.Reports;

namespace Ledger.Api.Contracts;

/// <summary>
/// One reversal made during the requested Dhaka day (attributed by
/// reversed_at and the original payment's branch).
/// </summary>
public sealed record DailyReversalResponse(
    Guid ReversalId,
    Guid PaymentId,
    string ReceiptNo,
    string Reason,
    DateTimeOffset ReversedAtUtc,
    long Amount,
    Guid StudentId,
    string StudentName)
{
    public static DailyReversalResponse From(DailyReversalItem item)
        => new(
            item.ReversalId,
            item.PaymentId,
            item.ReceiptNo,
            item.Reason,
            item.ReversedAtUtc,
            item.Amount,
            item.StudentId,
            item.StudentName);
}

/// <summary>
/// Daily collection report. `totalCollectedAmount` is the gross sum of
/// payments received on the Dhaka date; `totalReversedAmount` is the sum
/// of reversals made that day; `netAmount` is their difference.
/// `postedCount`/`reversedAmount` are retained for backward compatibility
/// (reversedAmount mirrors totalReversedAmount).
/// </summary>
public sealed record DailyCollectionResponse(
    Guid BranchId,
    DateOnly Date,
    DateTimeOffset FromUtcInclusive,
    DateTimeOffset ToUtcExclusive,
    long TotalCollectedAmount,
    int PostedCount,
    int ReversedCount,
    long ReversedAmount,
    IReadOnlyList<PaymentResponse> Payments,
    long TotalReversedAmount,
    long NetAmount,
    int ReceiptCount,
    IReadOnlyList<DailyReversalResponse> Reversals)
{
    public static DailyCollectionResponse From(DailyCollectionResult result)
        => new(
            result.BranchId,
            result.Date,
            result.FromUtcInclusive,
            result.ToUtcExclusive,
            result.TotalCollectedAmount,
            result.PostedCount,
            result.ReversedCount,
            result.ReversedAmount,
            result.Payments.Select(PaymentResponse.From).ToList(),
            result.TotalReversedAmount,
            result.NetAmount,
            result.ReceiptCount,
            result.Reversals.Select(DailyReversalResponse.From).ToList());
}
