using Ledger.Application.Fees;

namespace Ledger.UnitTests.Application;

public class FeeCalculatorTests
{
    private static CourseFeeInput Course(long fee, string name = "Course")
        => new(Guid.NewGuid(), name, fee);

    [Fact]
    public void Calculate_87Point5RoundsTo88_AwayFromZero()
    {
        // 1000 * 8.75% = 87.5 -> 88 (never banker's rounding).
        var result = FeeCalculator.Calculate([Course(1000L)], 8.75m);

        Assert.Equal(1000L, result.TotalFee);
        Assert.Equal(88L, result.TotalDiscount);
        Assert.Equal(912L, result.TotalPayable);
        var line = Assert.Single(result.Courses);
        Assert.Equal(88L, line.Discount);
        Assert.Equal(912L, line.Payable);
    }

    [Fact]
    public void Calculate_86Point5RoundsTo87_AwayFromZero()
    {
        // 1000 * 8.65% = 86.5 -> 87 (banker's rounding would give 86).
        var result = FeeCalculator.Calculate([Course(1000L)], 8.65m);

        Assert.Equal(87L, result.TotalDiscount);
        Assert.Equal(913L, result.TotalPayable);
    }

    [Fact]
    public void Calculate_ZeroPercentDiscount_IsZero()
    {
        var result = FeeCalculator.Calculate([Course(1000L), Course(2500L)], 0m);

        Assert.Equal(3500L, result.TotalFee);
        Assert.Equal(0L, result.TotalDiscount);
        Assert.Equal(3500L, result.TotalPayable);
        Assert.All(result.Courses, c => Assert.Equal(c.Fee, c.Payable));
    }

    [Fact]
    public void Calculate_HundredPercentDiscount_PayableZero()
    {
        var result = FeeCalculator.Calculate([Course(1000L), Course(2500L)], 100m);

        Assert.Equal(3500L, result.TotalDiscount);
        Assert.Equal(0L, result.TotalPayable);
        Assert.All(result.Courses, c =>
        {
            Assert.Equal(c.Fee, c.Discount);
            Assert.Equal(0L, c.Payable);
        });
    }

    [Fact]
    public void Calculate_MultipleCourses_ProportionalAllocation()
    {
        // Total 1250 @5% = 62.5 -> 63. Exact: 50.0 / 12.5 -> floors 50/12,
        // remaining 1 goes to the larger remainder (Science, 0.5).
        var result = FeeCalculator.Calculate(
            [Course(1000L, "Mathematics"), Course(250L, "Science")], 5m);

        Assert.Equal(1250L, result.TotalFee);
        Assert.Equal(63L, result.TotalDiscount);
        Assert.Equal(1187L, result.TotalPayable);
        Assert.Equal(50L, result.Courses[0].Discount);
        Assert.Equal(13L, result.Courses[1].Discount);
        Assert.Equal(950L, result.Courses[0].Payable);
        Assert.Equal(237L, result.Courses[1].Payable);
    }

    [Fact]
    public void Calculate_LargestRemainder_TieBreaksByOriginalOrder()
    {
        // 50 + 50 @5% = 5. Exact 2.5 / 2.5 -> floors 2/2, remaining 1 goes
        // to the first course in original order (deterministic tie-break).
        var result = FeeCalculator.Calculate([Course(50L, "A"), Course(50L, "B")], 5m);

        Assert.Equal(5L, result.TotalDiscount);
        Assert.Equal(3L, result.Courses[0].Discount);
        Assert.Equal(2L, result.Courses[1].Discount);
    }

    [Fact]
    public void Calculate_LargestRemainder_GoesToLargestFraction()
    {
        // 333 + 333 + 334 @10% = 100. Exact 33.3 / 33.3 / 33.4 -> floors
        // 33/33/33 (99), remaining 1 goes to the third course (0.4).
        var result = FeeCalculator.Calculate(
            [Course(333L, "A"), Course(333L, "B"), Course(334L, "C")], 10m);

        Assert.Equal(100L, result.TotalDiscount);
        Assert.Equal([33L, 33L, 34L], result.Courses.Select(c => c.Discount).ToArray());
    }

    [Fact]
    public void Calculate_PerCourseSumsEqualTotals()
    {
        var result = FeeCalculator.Calculate(
            [Course(999L), Course(1L), Course(12345L), Course(777L)], 12.75m);

        Assert.Equal(result.TotalFee, result.Courses.Sum(c => c.Fee));
        Assert.Equal(result.TotalDiscount, result.Courses.Sum(c => c.Discount));
        Assert.Equal(result.TotalPayable, result.Courses.Sum(c => c.Payable));
        Assert.Equal(result.TotalFee - result.TotalDiscount, result.TotalPayable);
        Assert.All(result.Courses, c =>
        {
            Assert.True(c.Discount <= c.Fee, "discount must never exceed fee");
            Assert.Equal(c.Fee - c.Discount, c.Payable);
        });
    }

    [Fact]
    public void Calculate_TwoDecimalPercent_12Point75()
    {
        var result = FeeCalculator.Calculate([Course(10000L)], 12.75m);

        Assert.Equal(1275L, result.TotalDiscount);
        Assert.Equal(8725L, result.TotalPayable);
    }

    [Fact]
    public void Calculate_RejectsNegativePercent()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => FeeCalculator.Calculate([Course(1000L)], -0.01m));
    }

    [Fact]
    public void Calculate_RejectsPercentAbove100()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => FeeCalculator.Calculate([Course(1000L)], 100.01m));
    }

    [Fact]
    public void Calculate_RejectsMoreThanTwoDecimalPlaces()
    {
        Assert.Throws<ArgumentException>(
            () => FeeCalculator.Calculate([Course(1000L)], 12.345m));
        Assert.Throws<ArgumentException>(
            () => FeeCalculator.Calculate([Course(1000L)], 0.001m));
    }

    [Fact]
    public void Calculate_RejectsEmptyCourseList()
    {
        Assert.Throws<ArgumentException>(
            () => FeeCalculator.Calculate([], 10m));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-1000)]
    public void Calculate_RejectsZeroOrNegativeFees(long fee)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => FeeCalculator.Calculate([Course(1000L), Course(fee)], 10m));
    }

    [Fact]
    public void Calculate_OverflowInFeeSum_ThrowsOverflowException()
    {
        Assert.Throws<OverflowException>(
            () => FeeCalculator.Calculate([Course(long.MaxValue), Course(1L)], 10m));
    }

    [Fact]
    public void Calculate_PreservesOriginalCourseOrder()
    {
        var first = Course(300L, "First");
        var second = Course(100L, "Second");
        var third = Course(200L, "Third");

        var result = FeeCalculator.Calculate([first, second, third], 10m);

        Assert.Equal(
            [first.CourseId, second.CourseId, third.CourseId],
            result.Courses.Select(c => c.CourseId).ToArray());
    }
}
