using Ledger.Domain.Entities;
using Ledger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Ledger.UnitTests.Infrastructure;

/// <summary>
/// Verifies the EF Core model built by LedgerDbContext without needing a
/// live PostgreSQL database: table/column names, bigint money columns,
/// numeric discount precision, unique constraints that back the domain
/// rules, and that receipt numbering never uses a database sequence.
/// </summary>
public class LedgerDbContextModelTests
{
    private static LedgerDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<LedgerDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=unused;Username=unused;Password=unused")
            .Options;
        return new LedgerDbContext(options);
    }

    private static IProperty GetProperty<T>(string propertyName)
    {
        using var context = CreateContext();
        return context.Model.FindEntityType(typeof(T))!.FindProperty(propertyName)!;
    }

    private static bool HasUniqueIndex<T>(params string[] propertyNames)
    {
        using var context = CreateContext();
        var entityType = context.Model.FindEntityType(typeof(T))!;
        return entityType.GetIndexes().Any(index =>
            index.IsUnique &&
            index.Properties.Select(p => p.Name).SequenceEqual(propertyNames));
    }

    [Fact]
    public void MoneyProperties_AreBigint()
    {
        Assert.Equal("bigint", GetProperty<Course>(nameof(Course.FeeAmount)).GetColumnType());
        Assert.Equal("bigint", GetProperty<EnrollmentCourse>(nameof(EnrollmentCourse.FeeAmount)).GetColumnType());
        Assert.Equal("bigint", GetProperty<Payment>(nameof(Payment.Amount)).GetColumnType());
        Assert.Equal("bigint", GetProperty<Payment>(nameof(Payment.ReceiptNumber)).GetColumnType());
        Assert.Equal("bigint", GetProperty<PaymentReversal>(nameof(PaymentReversal.Amount)).GetColumnType());
        Assert.Equal("bigint", GetProperty<BranchReceiptCounter>(nameof(BranchReceiptCounter.LastReceiptNumber)).GetColumnType());
    }

    [Fact]
    public void MoneyProperties_AreLong_InClrModel()
    {
        Assert.Equal(typeof(long), GetProperty<Payment>(nameof(Payment.Amount)).ClrType);
        Assert.Equal(typeof(long), GetProperty<Course>(nameof(Course.FeeAmount)).ClrType);
        Assert.Equal(typeof(decimal), GetProperty<Enrollment>(nameof(Enrollment.DiscountPercent)).ClrType);
    }

    [Fact]
    public void DiscountPercent_IsNumericWithPrecision()
    {
        var property = GetProperty<Enrollment>(nameof(Enrollment.DiscountPercent));

        Assert.Equal("numeric(9,4)", property.GetColumnType());
        Assert.Equal(9, property.GetPrecision());
        Assert.Equal(4, property.GetScale());
    }

    [Fact]
    public void ReceiptNumber_IsNeverDatabaseGenerated()
    {
        // No PostgreSQL sequence: receipt numbers come only from the
        // transactional counter table.
        Assert.Equal(
            ValueGenerated.Never,
            GetProperty<Payment>(nameof(Payment.ReceiptNumber)).ValueGenerated);
        Assert.Equal(
            ValueGenerated.Never,
            GetProperty<BranchReceiptCounter>(nameof(BranchReceiptCounter.LastReceiptNumber)).ValueGenerated);
        Assert.Equal(
            ValueGenerated.Never,
            GetProperty<BranchReceiptCounter>(nameof(BranchReceiptCounter.BranchId)).ValueGenerated);
    }

    [Fact]
    public void UniqueIndexes_BackDomainRules()
    {
        Assert.True(HasUniqueIndex<Branch>(nameof(Branch.Code)));
        Assert.True(HasUniqueIndex<Course>(nameof(Course.BranchId), nameof(Course.Code)));
        Assert.True(HasUniqueIndex<EnrollmentCourse>(
            nameof(EnrollmentCourse.EnrollmentId), nameof(EnrollmentCourse.CourseId)));
        Assert.True(HasUniqueIndex<Payment>(
            nameof(Payment.BranchId), nameof(Payment.ReceiptNumber)));
        Assert.True(HasUniqueIndex<PaymentReversal>(nameof(PaymentReversal.PaymentId)));
    }

    [Fact]
    public void BranchReceiptCounter_PrimaryKeyIsBranchId()
    {
        using var context = CreateContext();
        var entityType = context.Model.FindEntityType(typeof(BranchReceiptCounter))!;

        Assert.Equal(nameof(BranchReceiptCounter.BranchId), entityType.FindPrimaryKey()!.Properties.Single().Name);
        Assert.Equal("branch_receipt_counters", entityType.GetTableName());
    }

    [Fact]
    public void TableNames_AreSnakeCase()
    {
        using var context = CreateContext();

        Assert.Equal("branches", context.Model.FindEntityType(typeof(Branch))!.GetTableName());
        Assert.Equal("students", context.Model.FindEntityType(typeof(Student))!.GetTableName());
        Assert.Equal("courses", context.Model.FindEntityType(typeof(Course))!.GetTableName());
        Assert.Equal("enrollments", context.Model.FindEntityType(typeof(Enrollment))!.GetTableName());
        Assert.Equal("enrollment_courses", context.Model.FindEntityType(typeof(EnrollmentCourse))!.GetTableName());
        Assert.Equal("payments", context.Model.FindEntityType(typeof(Payment))!.GetTableName());
        Assert.Equal("payment_reversals", context.Model.FindEntityType(typeof(PaymentReversal))!.GetTableName());
    }

    [Fact]
    public void CheckConstraints_GuardMoneyAndDiscount()
    {
        using var context = CreateContext();

        // Check constraints are design-time (migration) metadata only.
        var constraintNames = context.GetService<IDesignTimeModel>().Model.GetEntityTypes()
            .SelectMany(e => e.GetCheckConstraints())
            .Select(c => c.Name)
            .ToList();

        Assert.Contains("ck_courses_fee_amount", constraintNames);
        Assert.Contains("ck_enrollment_courses_fee_amount", constraintNames);
        Assert.Contains("ck_payments_amount", constraintNames);
        Assert.Contains("ck_payments_receipt_number", constraintNames);
        Assert.Contains("ck_payment_reversals_amount", constraintNames);
        Assert.Contains("ck_enrollments_discount_percent", constraintNames);
        Assert.Contains("ck_branch_receipt_counters_last_receipt_number", constraintNames);
    }

    [Fact]
    public void PaymentRelationships_RestrictDeletes()
    {
        using var context = CreateContext();
        var paymentType = context.Model.FindEntityType(typeof(Payment))!;

        Assert.All(
            paymentType.GetForeignKeys(),
            fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));
    }

    [Fact]
    public void Timestamps_MapToTimestamptz()
    {
        Assert.Equal("timestamptz", GetProperty<Payment>(nameof(Payment.PaidAtUtc)).GetColumnType());
        Assert.Equal("timestamptz", GetProperty<Enrollment>(nameof(Enrollment.EnrolledAtUtc)).GetColumnType());
        Assert.Equal("timestamptz", GetProperty<Branch>(nameof(Branch.CreatedAtUtc)).GetColumnType());
    }
}
