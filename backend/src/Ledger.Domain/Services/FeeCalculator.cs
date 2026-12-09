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

    /// <summary>
    /// Allocates the total discount (computed on the summed fees, rounded
    /// AwayFromZero) across courses proportionally using the largest
    /// remainder method: each course first receives the floor of its exact
    /// proportional discount, then the remaining whole-Taka units go to the
    /// courses with the largest fractional remainders (ties broken by
    /// original order). Guarantees: sum(discounts) == total discount,
    /// 0 &lt;= discount[i] &lt;= fee[i] for every course. All arithmetic is
    /// checked integer/decimal math — no floating point.
    /// </summary>
    public static long[] AllocateDiscounts(IReadOnlyList<long> courseFees, decimal discountPercent)
    {
        ArgumentNullException.ThrowIfNull(courseFees);
        ValidateDiscountPercent(discountPercent);
        if (courseFees.Count == 0)
        {
            throw new ArgumentException("At least one course fee is required.", nameof(courseFees));
        }

        long totalFee = 0;
        foreach (var fee in courseFees)
        {
            if (fee < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(courseFees), fee, "Course fees must not be negative.");
            }

            totalFee = checked(totalFee + fee);
        }

        var totalDiscount = CalculateDiscountAmount(totalFee, discountPercent);

        var discounts = new long[courseFees.Count];
        var remainders = new decimal[courseFees.Count];
        long allocated = 0;
        for (var i = 0; i < courseFees.Count; i++)
        {
            var exact = courseFees[i] * discountPercent / 100m;
            var floor = (long)Math.Floor(exact);
            discounts[i] = floor;
            remainders[i] = exact - floor;
            allocated = checked(allocated + floor);
        }

        var remaining = totalDiscount - allocated;
        if (remaining < 0 || remaining > courseFees.Count)
        {
            // Mathematically unreachable (remaining is the rounded sum of
            // fractional parts, always within [0, count]); guard anyway so a
            // future change cannot silently corrupt snapshots.
            throw new InvalidOperationException("Discount allocation invariant violated.");
        }

        var byRemainder = Enumerable.Range(0, courseFees.Count)
            .OrderByDescending(i => remainders[i])
            .ThenBy(i => i)
            .Take((int)remaining);
        foreach (var index in byRemainder)
        {
            discounts[index] = checked(discounts[index] + 1);
        }

        for (var i = 0; i < discounts.Length; i++)
        {
            if (discounts[i] < 0 || discounts[i] > courseFees[i])
            {
                throw new InvalidOperationException("Discount allocation invariant violated.");
            }
        }

        return discounts;
    }
}
