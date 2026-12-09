using Ledger.Application.Payments;
using Ledger.Domain.Common;
using Ledger.Domain.Entities;
using Ledger.Domain.Enums;
using Ledger.Infrastructure.Common;
using Ledger.Infrastructure.Persistence;
using Ledger.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Ledger.IntegrationTests;

/// <summary>
/// Live-PostgreSQL tests for the gapless receipt counter, the migration,
/// and the payment-immutability guard. They require a disposable test
/// database (migrations are applied automatically) and no-op unless the
/// LEDGER_TEST_CONNECTION_STRING environment variable is set, e.g.:
///   Host=localhost;Port=55432;Database=student_fee_ledger_test;Username=postgres;Password=postgres
/// Filter with: dotnet test --filter "Category=LivePostgreSQL"
/// </summary>
[Trait("Category", "LivePostgreSQL")]
public class ReceiptCounterIntegrationTests
{
    private sealed record SeededBranch(Guid BranchId, Guid EnrollmentId);

    /// <summary>
    /// Returns the test connection string, or null when the environment
    /// variable is not set (tests then return without asserting anything).
    /// </summary>
    private static string? GetConnectionStringOrNull()
    {
        var connectionString = Environment.GetEnvironmentVariable("LEDGER_TEST_CONNECTION_STRING");
        return string.IsNullOrWhiteSpace(connectionString) ? null : connectionString;
    }

    private static LedgerDbContext CreateContext(string connectionString)
        => new(new DbContextOptionsBuilder<LedgerDbContext>()
            .UseNpgsql(connectionString)
            .Options);

    private static PaymentService CreatePaymentService(LedgerDbContext context)
        => new(
            new EnrollmentRepository(context),
            new PaymentRepository(context),
            new ReceiptNumberAllocator(context),
            new UnitOfWork(context),
            new SystemClock());

    private static async Task<SeededBranch> SeedBranchAsync(string connectionString)
    {
        var now = DateTimeOffset.UtcNow;
        var branch = Branch.Create(
            "Test Branch",
            "T" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(),
            now);
        var student = Student.Create(branch.Id, "Test Student", now);
        var course = Course.Create(branch.Id, "Test Course", "C1", 10_000L, now);
        var enrollment = Enrollment.Create(student.Id, branch.Id, now);
        enrollment.AddCourse(course);
        var counter = BranchReceiptCounter.Create(branch.Id, now);

        await using var context = CreateContext(connectionString);
        // Idempotent: ensures the schema exists regardless of test order.
        await context.Database.MigrateAsync();
        context.Branches.Add(branch);
        context.Students.Add(student);
        context.Courses.Add(course);
        context.Enrollments.Add(enrollment);
        context.BranchReceiptCounters.Add(counter);
        await context.SaveChangesAsync();

        return new SeededBranch(branch.Id, enrollment.Id);
    }

    [Fact]
    public async Task RecordPayment_AssignsGaplessReceiptNumbersPerBranch()
    {
        var connectionString = GetConnectionStringOrNull();
        if (connectionString is null)
        {
            return;
        }
        await using (var setup = CreateContext(connectionString))
        {
            await setup.Database.MigrateAsync();
        }

        var seed = await SeedBranchAsync(connectionString);

        await using var context = CreateContext(connectionString);
        var service = CreatePaymentService(context);

        var first = await service.RecordPaymentAsync(new RecordPaymentRequest(
            seed.EnrollmentId, seed.BranchId, 5_000L, PaymentMethod.Cash, "tester"));
        var second = await service.RecordPaymentAsync(new RecordPaymentRequest(
            seed.EnrollmentId, seed.BranchId, 6_000L, PaymentMethod.BankTransfer, "tester"));

        Assert.Equal(1L, first.ReceiptNumber);
        Assert.Equal(2L, second.ReceiptNumber);
    }

    [Fact]
    public async Task ReceiptCounter_RollbackDoesNotBurnNumber()
    {
        var connectionString = GetConnectionStringOrNull();
        if (connectionString is null)
        {
            return;
        }
        var seed = await SeedBranchAsync(connectionString);
        var now = DateTimeOffset.UtcNow;

        // Allocate a number and insert a payment, then roll the whole
        // transaction back: the counter increment must roll back with it.
        await using (var context = CreateContext(connectionString))
        {
            await using var transaction = await context.Database.BeginTransactionAsync();
            var receiptNumber = await new ReceiptNumberAllocator(context)
                .AllocateNextAsync(seed.BranchId);
            Assert.Equal(1L, receiptNumber);

            context.Payments.Add(new Payment(
                Guid.NewGuid(), seed.BranchId, seed.EnrollmentId,
                receiptNumber, 1_000L, PaymentMethod.Cash, now, "tester"));
            await context.SaveChangesAsync();

            await transaction.RollbackAsync();
        }

        // The next allocation reuses the rolled-back number: still gapless.
        await using (var context = CreateContext(connectionString))
        {
            await using var transaction = await context.Database.BeginTransactionAsync();
            var receiptNumber = await new ReceiptNumberAllocator(context)
                .AllocateNextAsync(seed.BranchId);
            Assert.Equal(1L, receiptNumber);
            await transaction.CommitAsync();
        }
    }

    [Fact]
    public async Task ReceiptCounter_ConcurrentAllocations_GetDistinctNumbers()
    {
        var connectionString = GetConnectionStringOrNull();
        if (connectionString is null)
        {
            return;
        }
        var seed = await SeedBranchAsync(connectionString);

        await using var contextA = CreateContext(connectionString);
        await using var contextB = CreateContext(connectionString);
        await using var transactionA = await contextA.Database.BeginTransactionAsync();
        await using var transactionB = await contextB.Database.BeginTransactionAsync();

        // A allocates first and holds the counter row lock.
        var numberA = await new ReceiptNumberAllocator(contextA)
            .AllocateNextAsync(seed.BranchId);

        // B's UPDATE blocks on A's row lock until A commits (PostgreSQL
        // serializes allocators across app instances; no Redis involved).
        var allocationB = new ReceiptNumberAllocator(contextB)
            .AllocateNextAsync(seed.BranchId);
        await Task.Delay(500);
        Assert.False(allocationB.IsCompleted);

        await transactionA.CommitAsync();
        var numberB = await allocationB;
        await transactionB.CommitAsync();

        Assert.Equal(1L, numberA);
        Assert.Equal(2L, numberB);
    }

    [Fact]
    public async Task PaymentImmutability_UpdateAndDelete_AreRejected()
    {
        var connectionString = GetConnectionStringOrNull();
        if (connectionString is null)
        {
            return;
        }
        var seed = await SeedBranchAsync(connectionString);

        Guid paymentId;
        await using (var context = CreateContext(connectionString))
        {
            var payment = await CreatePaymentService(context).RecordPaymentAsync(
                new RecordPaymentRequest(
                    seed.EnrollmentId, seed.BranchId, 5_000L, PaymentMethod.Cash, "tester"));
            paymentId = payment.Id;
        }

        await using (var context = CreateContext(connectionString))
        {
            var payment = await context.Payments.SingleAsync(x => x.Id == paymentId);
            context.Entry(payment).Property(nameof(Payment.Amount)).CurrentValue =
                payment.Amount + 1L;

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => context.SaveChangesAsync());
        }

        await using (var context = CreateContext(connectionString))
        {
            var payment = await context.Payments.SingleAsync(x => x.Id == paymentId);
            context.Payments.Remove(payment);

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => context.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task ConcurrentReversals_ExactlyOneSucceeds()
    {
        var connectionString = GetConnectionStringOrNull();
        if (connectionString is null)
        {
            return;
        }
        var seed = await SeedBranchAsync(connectionString);

        Guid paymentId;
        await using (var context = CreateContext(connectionString))
        {
            var payment = await CreatePaymentService(context).RecordPaymentAsync(
                new RecordPaymentRequest(
                    seed.EnrollmentId, seed.BranchId, 5_000L, PaymentMethod.Cash, "tester"));
            paymentId = payment.Id;
        }

        async Task<bool> TryReverseAsync()
        {
            await using var context = CreateContext(connectionString);
            try
            {
                await CreatePaymentService(context).ReversePaymentAsync(
                    new ReversePaymentRequest(paymentId, "Concurrent reversal", "tester"));
                return true;
            }
            catch (Exception ex) when (ex is DomainException or DbUpdateException)
            {
                // Loser paths: domain guard (already reversed) or the unique
                // index on payment_reversals.payment_id (PostgreSQL, 23505).
                return false;
            }
        }

        var results = await Task.WhenAll(TryReverseAsync(), TryReverseAsync());
        Assert.Single(results, succeeded => succeeded);

        await using var verify = CreateContext(connectionString);
        Assert.Equal(1, await verify.PaymentReversals.CountAsync(r => r.PaymentId == paymentId));
    }
}
