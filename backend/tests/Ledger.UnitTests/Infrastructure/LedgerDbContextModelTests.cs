using Ledger.Domain.Entities;
using Ledger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Ledger.UnitTests.Infrastructure;

/// <summary>
/// Verifies the EF model against the required schema without a live
/// database: tables/columns (CHAR(3), CHAR(10), NUMERIC(5,2), BIGINT money,
/// last_number), required indexes, unique constraints, and that receipt
/// numbering never uses a database sequence.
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

    private static bool HasIndex<T>(params string[] propertyNames)
    {
        using var context = CreateContext();
        var entityType = context.Model.FindEntityType(typeof(T))!;
        return entityType.GetIndexes().Any(index =>
            index.Properties.Select(p => p.Name).SequenceEqual(propertyNames));
    }

    [Fact]
    public void RequiredSchema_TablesExist()
    {
        using var context = CreateContext();

        Assert.Equal("branches", context.Model.FindEntityType(typeof(Branch))!.GetTableName());
        Assert.Equal("branch_receipt_counters", context.Model.FindEntityType(typeof(BranchReceiptCounter))!.GetTableName());
        Assert.Equal("programs", context.Model.FindEntityType(typeof(Program))!.GetTableName());
        Assert.Equal("courses", context.Model.FindEntityType(typeof(Course))!.GetTableName());
        Assert.Equal("students", context.Model.FindEntityType(typeof(Student))!.GetTableName());
        Assert.Equal("student_courses", context.Model.FindEntityType(typeof(StudentCourse))!.GetTableName());
        Assert.Equal("payments", context.Model.FindEntityType(typeof(Payment))!.GetTableName());
        Assert.Equal("payment_reversals", context.Model.FindEntityType(typeof(PaymentReversal))!.GetTableName());

        // Obsolete enrollment tables must not exist in the model.
        Assert.Null(context.Model.FindEntityType("Ledger.Domain.Entities.Enrollment"));
        Assert.Null(context.Model.FindEntityType("Ledger.Domain.Entities.EnrollmentCourse"));
    }

    [Fact]
    public void MoneyProperties_AreBigint_AndLongInClr()
    {
        Assert.Equal("bigint", GetProperty<Course>(nameof(Course.FeeAmount)).GetColumnType());
        Assert.Equal("bigint", GetProperty<Student>(nameof(Student.TotalFee)).GetColumnType());
        Assert.Equal("bigint", GetProperty<Student>(nameof(Student.TotalDiscount)).GetColumnType());
        Assert.Equal("bigint", GetProperty<Student>(nameof(Student.TotalPayable)).GetColumnType());
        Assert.Equal("bigint", GetProperty<StudentCourse>(nameof(StudentCourse.FeeAmount)).GetColumnType());
        Assert.Equal("bigint", GetProperty<StudentCourse>(nameof(StudentCourse.DiscountAmount)).GetColumnType());
        Assert.Equal("bigint", GetProperty<StudentCourse>(nameof(StudentCourse.PayableAmount)).GetColumnType());
        Assert.Equal("bigint", GetProperty<Payment>(nameof(Payment.Amount)).GetColumnType());
        Assert.Equal("bigint", GetProperty<BranchReceiptCounter>(nameof(BranchReceiptCounter.LastNumber)).GetColumnType());

        Assert.Equal(typeof(long), GetProperty<Payment>(nameof(Payment.Amount)).ClrType);
        Assert.Equal(typeof(long), GetProperty<Student>(nameof(Student.TotalPayable)).ClrType);
        Assert.Equal(typeof(decimal), GetProperty<Student>(nameof(Student.DiscountPercent)).ClrType);
    }

    [Fact]
    public void DiscountPercent_IsNumeric52_AndBranchAndReceiptColumnsAreChar()
    {
        var discount = GetProperty<Student>(nameof(Student.DiscountPercent));
        Assert.Equal("numeric(5,2)", discount.GetColumnType());
        Assert.Equal(5, discount.GetPrecision());
        Assert.Equal(2, discount.GetScale());

        Assert.Equal("char(3)", GetProperty<Branch>(nameof(Branch.Code)).GetColumnType());
        Assert.Equal("char(10)", GetProperty<Payment>(nameof(Payment.ReceiptNo)).GetColumnType());
    }

    [Fact]
    public void ReceiptNumbering_IsNeverDatabaseGenerated()
    {
        Assert.Equal(
            ValueGenerated.Never,
            GetProperty<Payment>(nameof(Payment.ReceiptNo)).ValueGenerated);
        Assert.Equal(
            ValueGenerated.Never,
            GetProperty<BranchReceiptCounter>(nameof(BranchReceiptCounter.LastNumber)).ValueGenerated);
        Assert.Equal(
            ValueGenerated.Never,
            GetProperty<BranchReceiptCounter>(nameof(BranchReceiptCounter.BranchId)).ValueGenerated);
    }

    [Fact]
    public void UniqueConstraints_BackDomainRules()
    {
        Assert.True(HasUniqueIndex<Branch>(nameof(Branch.Code)));
        Assert.True(HasUniqueIndex<Payment>(nameof(Payment.ReceiptNo)));
        Assert.True(HasUniqueIndex<Payment>(nameof(Payment.IdempotencyKey)));
        Assert.True(HasUniqueIndex<PaymentReversal>(nameof(PaymentReversal.PaymentId)));
        Assert.True(HasUniqueIndex<PaymentReversal>(nameof(PaymentReversal.IdempotencyKey)));
        Assert.True(HasUniqueIndex<StudentCourse>(nameof(StudentCourse.StudentId), nameof(StudentCourse.CourseId)));
    }

    [Fact]
    public void RequiredIndexes_Exist()
    {
        Assert.True(HasIndex<Payment>(nameof(Payment.BranchId), nameof(Payment.ReceivedAtUtc)));
        Assert.True(HasIndex<PaymentReversal>(nameof(PaymentReversal.ReversedAtUtc)));
        Assert.True(HasIndex<Payment>(nameof(Payment.StudentId)));
        Assert.True(HasIndex<Student>(nameof(Student.Mobile)));
        Assert.True(HasIndex<Student>(nameof(Student.Name)));
    }

    [Fact]
    public void BranchReceiptCounter_PrimaryKeyIsBranchId()
    {
        using var context = CreateContext();
        var entityType = context.Model.FindEntityType(typeof(BranchReceiptCounter))!;

        Assert.Equal(nameof(BranchReceiptCounter.BranchId), entityType.FindPrimaryKey()!.Properties.Single().Name);
    }

    [Fact]
    public void ColumnNames_MatchRequiredSchema()
    {
        Assert.Equal("fee", GetProperty<Course>(nameof(Course.FeeAmount)).GetColumnName());
        Assert.Equal("last_number", GetProperty<BranchReceiptCounter>(nameof(BranchReceiptCounter.LastNumber)).GetColumnName());
        Assert.Equal("receipt_no", GetProperty<Payment>(nameof(Payment.ReceiptNo)).GetColumnName());
        Assert.Equal("received_at", GetProperty<Payment>(nameof(Payment.ReceivedAtUtc)).GetColumnName());
        Assert.Equal("idempotency_key", GetProperty<Payment>(nameof(Payment.IdempotencyKey)).GetColumnName());
        Assert.Equal("reversed_at", GetProperty<PaymentReversal>(nameof(PaymentReversal.ReversedAtUtc)).GetColumnName());
        Assert.Equal("total_payable", GetProperty<Student>(nameof(Student.TotalPayable)).GetColumnName());
        Assert.Equal("course_name", GetProperty<StudentCourse>(nameof(StudentCourse.CourseName)).GetColumnName());
        Assert.Equal("created_at", GetProperty<Program>(nameof(Program.CreatedAtUtc)).GetColumnName());
    }

    [Fact]
    public void CheckConstraints_GuardMoneyDiscountAndTotals()
    {
        using var context = CreateContext();

        var constraintNames = context.GetService<IDesignTimeModel>().Model.GetEntityTypes()
            .SelectMany(e => e.GetCheckConstraints())
            .Select(c => c.Name)
            .ToList();

        Assert.Contains("ck_courses_fee", constraintNames);
        Assert.Contains("ck_payments_amount", constraintNames);
        Assert.Contains("ck_students_discount_percent", constraintNames);
        Assert.Contains("ck_students_total_payable", constraintNames);
        Assert.Contains("ck_student_courses_payable_eq_fee_minus_discount", constraintNames);
        Assert.Contains("ck_branch_receipt_counters_last_number", constraintNames);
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
        Assert.Equal("timestamptz", GetProperty<Payment>(nameof(Payment.ReceivedAtUtc)).GetColumnType());
        Assert.Equal("timestamptz", GetProperty<PaymentReversal>(nameof(PaymentReversal.ReversedAtUtc)).GetColumnType());
        Assert.Equal("timestamptz", GetProperty<Student>(nameof(Student.CreatedAtUtc)).GetColumnType());
        Assert.Equal("timestamptz", GetProperty<Program>(nameof(Program.CreatedAtUtc)).GetColumnType());
    }
}
