using Ledger.Application.Reports;

namespace Ledger.Api.Contracts;

public sealed record DailyCollectionMethodTotalResponse(
    string Method,
    long Amount,
    int Count)
{
    public static DailyCollectionMethodTotalResponse From(DailyCollectionMethodTotal total)
        => new(total.Method.ToString(), total.Amount, total.Count);
}

public sealed record DailyCollectionResponse(
    Guid BranchId,
    DateOnly Date,
    DateTimeOffset FromUtcInclusive,
    DateTimeOffset ToUtcExclusive,
    long TotalCollectedAmount,
    int PostedCount,
    int ReversedCount,
    long ReversedAmount,
    IReadOnlyList<DailyCollectionMethodTotalResponse> ByMethod,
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
            result.ByMethod.Select(DailyCollectionMethodTotalResponse.From).ToList(),
            result.Payments.Select(PaymentResponse.From).ToList());
}
