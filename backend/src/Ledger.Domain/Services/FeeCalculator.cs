namespace Ledger.Domain.Services;

/// <summary>
/// Money arithmetic. All amounts are whole Taka stored as <see cref="long"/>
/// (bigint); discount percentages are <see cref="decimal"/>. The discount
/// amount is rounded with <see cref="MidpointRounding.AwayFromZero"/> —
/// never the default banker's rounding (project rule).
/// </summary>
public static class FeeCalculator
{
    public const decimal MinDiscountPercent = 0m;
    public const decimal MaxDiscountPercent = 100m;

    public static void ValidateDiscountPercent(decimal discountPercent)
    {
        if (discountPercent < MinDiscountPercent || discountPercent > MaxDiscountPercent)
        {
            throw new ArgumentOutOfRangeException(
                nameof(discountPercent),
                discountPercent,
                "Discount percent must be between 0 and 100.");
        }
    }

    public static long CalculateDiscountAmount(long totalFeeAmount, decimal discountPercent)
    {
        if (totalFeeAmount < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(totalFeeAmount), totalFeeAmount, "Total fee must not be negative.");
        }

        ValidateDiscountPercent(discountPercent);

        var rawDiscount = totalFeeAmount * discountPercent / 100m;
        return (long)Math.Round(rawDiscount, MidpointRounding.AwayFromZero);
    }

    public static long CalculatePayableAmount(long totalFeeAmount, decimal discountPercent)
    {
        return checked(totalFeeAmount - CalculateDiscountAmount(totalFeeAmount, discountPercent));
    }
}
