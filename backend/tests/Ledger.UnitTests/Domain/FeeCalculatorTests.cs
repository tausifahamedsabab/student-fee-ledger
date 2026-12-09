using Ledger.Domain.Services;

namespace Ledger.UnitTests.Domain;

public class FeeCalculatorTests
{
    // total, percent (as string: decimal literals are not valid attribute arguments), expected discount (AwayFromZero)
    [Theory]
    [InlineData(1000L, "0", 0L)]
    [InlineData(1000L, "100", 1000L)]
    [InlineData(250L, "5", 13L)]        // 12.5 -> 13 (banker's rounding would give 12)
    [InlineData(150L, "5", 8L)]         // 7.5 -> 8
    [InlineData(50L, "5", 3L)]          // 2.5 -> 3 (banker's rounding would give 2)
    [InlineData(333L, "15", 50L)]       // 49.95 -> 50
    [InlineData(999L, "33.333", 333L)]  // 332.99667 -> 333
    public void CalculateDiscountAmount_RoundsAwayFromZero(long total, string percent, long expected)
    {
        Assert.Equal(expected, FeeCalculator.CalculateDiscountAmount(total, decimal.Parse(percent)));
    }

    [Theory]
    [InlineData(1000L, "-0.01")]
    [InlineData(1000L, "100.01")]
    public void CalculateDiscountAmount_RejectsPercentOutsideRange(long total, string percent)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => FeeCalculator.CalculateDiscountAmount(total, decimal.Parse(percent)));
    }

    [Fact]
    public void CalculateDiscountAmount_RejectsNegativeTotal()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => FeeCalculator.CalculateDiscountAmount(-1L, 10m));
    }

    [Fact]
    public void CalculatePayableAmount_IsTotalMinusDiscount()
    {
        Assert.Equal(237L, FeeCalculator.CalculatePayableAmount(250L, 5m));
        Assert.Equal(0L, FeeCalculator.CalculatePayableAmount(1000L, 100m));
    }
}
