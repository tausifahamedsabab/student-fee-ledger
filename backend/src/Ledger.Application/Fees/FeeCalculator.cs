using DomainFeeCalculator = Ledger.Domain.Services.FeeCalculator;

namespace Ledger.Application.Fees;

/// <summary>One course fee input for <see cref="FeeCalculator"/>.</summary>
public sealed record CourseFeeInput(Guid CourseId, string CourseName, long FeeAmount);

/// <summary>Per-course fee/discount/payable allocation (whole Taka).</summary>
public sealed record CourseFeeAllocation(
    Guid CourseId,
    string CourseName,
    long Fee,
    long Discount,
    long Payable);

/// <summary>Admission fee calculation result: per-course allocations plus totals.</summary>
public sealed record FeeCalculation(
    long TotalFee,
    long TotalDiscount,
    long TotalPayable,
    IReadOnlyList<CourseFeeAllocation> Courses);

/// <summary>
/// Pure fee/discount calculator for admissions. No EF Core, PostgreSQL,
/// Redis, HTTP, or external-service dependencies — plain checked integer
/// and decimal arithmetic only (never floating point for money/discounts).
/// The rounding/allocation primitive lives in the Domain
/// (<c>Ledger.Domain.Services.FeeCalculator</c>); this type adds the
/// admission-level input rules (positive fees, ≤2 decimal places).
/// </summary>
public static class FeeCalculator
{
    public static FeeCalculation Calculate(
        IReadOnlyList<CourseFeeInput> courses,
        decimal discountPercent)
    {
        ArgumentNullException.ThrowIfNull(courses);
        if (courses.Count == 0)
        {
            throw new ArgumentException("At least one course is required.", nameof(courses));
        }

        DomainFeeCalculator.ValidateDiscountPercent(discountPercent);
        if (discountPercent * 100m != decimal.Truncate(discountPercent * 100m))
        {
            throw new ArgumentException(
                "Discount percent must have at most 2 decimal places.", nameof(discountPercent));
        }

        foreach (var course in courses)
        {
            if (course.FeeAmount <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(courses), course.FeeAmount,
                    "Course fees must be positive whole Taka amounts.");
            }
        }

        var discounts = DomainFeeCalculator.AllocateDiscounts(
            courses.Select(c => c.FeeAmount).ToList(),
            discountPercent);

        var allocations = new List<CourseFeeAllocation>(courses.Count);
        long totalFee = 0;
        long totalDiscount = 0;
        long totalPayable = 0;
        for (var i = 0; i < courses.Count; i++)
        {
            var fee = courses[i].FeeAmount;
            var discount = discounts[i];
            var payable = checked(fee - discount);
            allocations.Add(new CourseFeeAllocation(
                courses[i].CourseId, courses[i].CourseName, fee, discount, payable));
            totalFee = checked(totalFee + fee);
            totalDiscount = checked(totalDiscount + discount);
            totalPayable = checked(totalPayable + payable);
        }

        return new FeeCalculation(totalFee, totalDiscount, totalPayable, allocations);
    }
}
