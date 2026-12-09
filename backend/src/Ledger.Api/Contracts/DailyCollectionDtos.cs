using Ledger.Application.Reports;

namespace Ledger.Api.Contracts;

public sealed record DailyCollectionResponse(
    Guid BranchId,
    DateOnly Date,
    DateTimeOffset FromUtcInclusive,
    DateTimeOffset ToUtcExclusive,
    long TotalCollectedAmount,
    int PostedCount,
    int ReversedCount,
    long ReversedAmount,
    IReadOnlyList<PaymentResponse> Payments)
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
            result.Payments.Select(PaymentResponse.From).ToList());
}
