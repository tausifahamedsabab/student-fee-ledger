using Ledger.Application.Payments;
using Ledger.Application.Students;
using Ledger.Domain.Common;
using Ledger.Domain.Entities;
using Ledger.Infrastructure.Common;
using Ledger.Infrastructure.Persistence;
using Ledger.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Ledger.IntegrationTests;

/// <summary>
/// Financial correctness under concurrency, against live PostgreSQL:
/// student-row locking + due validation, atomic counter+insert, gapless
/// receipt numbers per branch, idempotent replays (including concurrent
/// duplicates), single full reversals, and due recalculation.
/// No-ops unless LEDGER_TEST_CONNECTION_STRING is set.
/// </summary>
[Trait("Category", "LivePostgreSQL")]
public class FinancialConcurrencyIntegrationTests
{
    private sealed record SeededStudent(Guid BranchId, string BranchCode, Guid StudentId, long TotalPayable);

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
            new StudentRepository(context),
            new BranchRepository(context),
            new PaymentRepository(context),
            new ReceiptNumberAllocator(context),
            new UnitOfWork(context),
            new SystemClock());

    private static StudentService CreateStudentService(LedgerDbContext context)
        => new(new StudentRepository(context), new PaymentRepository(context));

    private static string RandomBranchCode()
        => (Math.Abs(Guid.NewGuid().GetHashCode()) % 1000).ToString("D3");

    private static bool IsUniqueViolation(DbUpdateException ex)
        => ex.InnerException is PostgresException { SqlState: "23505" };

    /// <summary>Seeds branch+program+course+student (one course) with retries on branch-code collision.</summary>
    private static async Task<SeededStudent> SeedAsync(
        string connectionString, long courseFee, decimal discountPercent = 0m)
    {
        var now = DateTimeOffset.UtcNow;

        for (var attempt = 0; attempt < 25; attempt++)
        {
            var code = RandomBranchCode();
            var branch = Branch.Create("Fin Branch", code);
            var program = Ledger.Domain.Entities.Program.Create("Fin Program", now);
            var course = Course.Create(program.Id, "Fin Course", courseFee);
            var student = Student.Admit(
                branch.Id, program.Id, "Fin Student", "01700000000", discountPercent, [course], now);
            var counter = BranchReceiptCounter.Create(branch.Id);

            await using var context = CreateContext(connectionString);
            await context.Database.MigrateAsync();
            context.Branches.Add(branch);
            context.Programs.Add(program);
            context.Courses.Add(course);
            context.Students.Add(student);
            context.BranchReceiptCounters.Add(counter);
            try
            {
                await context.SaveChangesAsync();
                return new SeededStudent(branch.Id, code, student.Id, student.TotalPayable);
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                context.ChangeTracker.Clear();
                if (attempt == 24) throw;
            }
        }

        throw new InvalidOperationException("Could not allocate a unique 3-char branch code.");
    }

    private static async Task<(bool Ok, Exception? Error)> TryRecordAsync(
        string connectionString, Guid studentId, Guid branchId, long amount, string idempotencyKey)
    {
        await using var context = CreateContext(connectionString);
        try
        {
            await CreatePaymentService(context).RecordPaymentAsync(
                new RecordPaymentRequest(studentId, branchId, amount, idempotencyKey));
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex);
        }
    }

    [Fact]
    public async Task ConcurrentPayments_SameStudentFullDue_ExactlyOneSucceeds_NoOverpayNoBurn()
    {
        var connectionString = GetConnectionStringOrNull();
        if (connectionString is null) return;
        var seed = await SeedAsync(connectionString, courseFee: 10_000L);

        // Two simultaneous payments each covering the FULL remaining due.
        // The student-row lock serializes them: the loser re-reads due = 0
        // after the winner commits and is rejected before allocating.
        var results = await Task.WhenAll(
            TryRecordAsync(connectionString, seed.StudentId, seed.BranchId, 10_000L, Guid.NewGuid().ToString()),
            TryRecordAsync(connectionString, seed.StudentId, seed.BranchId, 10_000L, Guid.NewGuid().ToString()));

        Assert.Single(results, r => r.Ok);
        var loserError = Assert.Single(results, r => !r.Ok).Error;
        Assert.IsType<DomainException>(loserError);

        await using var context = CreateContext(connectionString);
        Assert.Equal(1, await context.Payments.CountAsync(p => p.StudentId == seed.StudentId));
        Assert.Equal(10_000L, await new PaymentRepository(context)
            .GetNetPaidAmountByStudentAsync(seed.StudentId));

        // Loser burned no receipt number: counter is exactly 1 and gapless.
        var counter = await context.BranchReceiptCounters.SingleAsync(c => c.BranchId == seed.BranchId);
        Assert.Equal(1L, counter.LastNumber);
        var payment = await context.Payments.SingleAsync(p => p.StudentId == seed.StudentId);
        Assert.Equal($"{seed.BranchCode}0000001", payment.ReceiptNo);
    }

    [Fact]
    public async Task ConcurrentPayments_DifferentBranches_IndependentGaplessCounters()
    {
        var connectionString = GetConnectionStringOrNull();
        if (connectionString is null) return;
        var seedA = await SeedAsync(connectionString, courseFee: 10_000L);
        var seedB = await SeedAsync(connectionString, courseFee: 10_000L);

        var results = await Task.WhenAll(
            TryRecordAsync(connectionString, seedA.StudentId, seedA.BranchId, 100L, Guid.NewGuid().ToString()),
            TryRecordAsync(connectionString, seedB.StudentId, seedB.BranchId, 100L, Guid.NewGuid().ToString()));

        Assert.All(results, r => Assert.True(r.Ok, r.Error?.Message));

        await using var context = CreateContext(connectionString);
        var receipts = await context.Payments
            .Where(p => p.StudentId == seedA.StudentId || p.StudentId == seedB.StudentId)
            .Select(p => p.ReceiptNo)
            .ToListAsync();
        Assert.Contains($"{seedA.BranchCode}0000001", receipts);
        Assert.Contains($"{seedB.BranchCode}0000001", receipts);
    }

    [Fact]
    public async Task ConcurrentDuplicateIdempotencyKey_SamePaymentReturnedOnce()
    {
        var connectionString = GetConnectionStringOrNull();
        if (connectionString is null) return;
        var seed = await SeedAsync(connectionString, courseFee: 10_000L);
        var sharedKey = Guid.NewGuid().ToString();

        async Task<RecordPaymentResult> PayOnceAsync()
        {
            await using var context = CreateContext(connectionString);
            return await CreatePaymentService(context).RecordPaymentAsync(
                new RecordPaymentRequest(seed.StudentId, seed.BranchId, 1_000L, sharedKey));
        }

        var results = await Task.WhenAll(PayOnceAsync(), PayOnceAsync());

        // Both callers succeed and observe the SAME payment; only one is new.
        Assert.Equal(results[0].Payment.Id, results[1].Payment.Id);
        Assert.Equal(results[0].Payment.ReceiptNo, results[1].Payment.ReceiptNo);
        Assert.Single(results, r => r.IsNew);

        await using var verify = CreateContext(connectionString);
        Assert.Equal(1, await verify.Payments.CountAsync(p => p.StudentId == seed.StudentId));

        // And no receipt number was burned by the loser: a fresh key gets #2.
        var next = await CreatePaymentService(verify).RecordPaymentAsync(
            new RecordPaymentRequest(seed.StudentId, seed.BranchId, 500L, Guid.NewGuid().ToString()));
        Assert.Equal($"{seed.BranchCode}0000002", next.Payment.ReceiptNo);
    }

    [Fact]
    public async Task ConcurrentDuplicateReversalKey_SameReversalReturnedOnce()
    {
        var connectionString = GetConnectionStringOrNull();
        if (connectionString is null) return;
        var seed = await SeedAsync(connectionString, courseFee: 10_000L);

        Guid paymentId;
        await using (var context = CreateContext(connectionString))
        {
            var paid = await CreatePaymentService(context).RecordPaymentAsync(
                new RecordPaymentRequest(seed.StudentId, seed.BranchId, 3_000L, Guid.NewGuid().ToString()));
            paymentId = paid.Payment.Id;
        }

        var sharedKey = Guid.NewGuid().ToString();
        async Task<ReversePaymentResult> ReverseOnceAsync()
        {
            await using var context = CreateContext(connectionString);
            return await CreatePaymentService(context).ReversePaymentAsync(
                new ReversePaymentRequest(paymentId, "Concurrent reversal", sharedKey));
        }

        var results = await Task.WhenAll(ReverseOnceAsync(), ReverseOnceAsync());

        Assert.Equal(results[0].Reversal.Id, results[1].Reversal.Id);
        Assert.Single(results, r => r.IsNew);

        await using var verify = CreateContext(connectionString);
        Assert.Equal(1, await verify.PaymentReversals.CountAsync(r => r.PaymentId == paymentId));
        // Original payment record preserved verbatim.
        var payment = await verify.Payments.SingleAsync(p => p.Id == paymentId);
        Assert.Equal(3_000L, payment.Amount);
        Assert.Equal(0L, await new PaymentRepository(verify)
            .GetNetPaidAmountByStudentAsync(seed.StudentId));
    }

    [Fact]
    public async Task Reversal_FreesDue_ThenNewPaymentSucceedsWithNextReceipt()
    {
        var connectionString = GetConnectionStringOrNull();
        if (connectionString is null) return;
        var seed = await SeedAsync(connectionString, courseFee: 10_000L);

        await using var context = CreateContext(connectionString);
        var service = CreatePaymentService(context);

        var first = await service.RecordPaymentAsync(new RecordPaymentRequest(
            seed.StudentId, seed.BranchId, 10_000L, Guid.NewGuid().ToString()));
        Assert.Equal($"{seed.BranchCode}0000001", first.Payment.ReceiptNo);

        // Due is now 0: another payment must be rejected.
        await Assert.ThrowsAsync<DomainException>(() => service.RecordPaymentAsync(
            new RecordPaymentRequest(seed.StudentId, seed.BranchId, 1L, Guid.NewGuid().ToString())));

        await service.ReversePaymentAsync(new ReversePaymentRequest(
            first.Payment.Id, "Paid by mistake", Guid.NewGuid().ToString()));

        // Reversal restored the full due; paying again succeeds and takes
        // the NEXT gapless receipt number (reversals don't reuse numbers).
        var second = await service.RecordPaymentAsync(new RecordPaymentRequest(
            seed.StudentId, seed.BranchId, 10_000L, Guid.NewGuid().ToString()));
        Assert.True(second.IsNew);
        Assert.Equal($"{seed.BranchCode}0000002", second.Payment.ReceiptNo);

        var details = await CreateStudentService(context).GetDetailsAsync(seed.StudentId);
        Assert.Equal(10_000L, details.NetPaidAmount);
        Assert.Equal(0L, details.DueAmount);
    }

    [Fact]
    public async Task DueCalculation_ExcludesReversedPayments()
    {
        var connectionString = GetConnectionStringOrNull();
        if (connectionString is null) return;

        // 10000 fee with 10% discount -> payable 9000.
        var seed = await SeedAsync(connectionString, courseFee: 10_000L, discountPercent: 10m);
        Assert.Equal(9_000L, seed.TotalPayable);

        await using var context = CreateContext(connectionString);
        var service = CreatePaymentService(context);

        await service.RecordPaymentAsync(new RecordPaymentRequest(
            seed.StudentId, seed.BranchId, 4_000L, Guid.NewGuid().ToString()));
        var reversedPayment = await service.RecordPaymentAsync(new RecordPaymentRequest(
            seed.StudentId, seed.BranchId, 3_000L, Guid.NewGuid().ToString()));
        await service.ReversePaymentAsync(new ReversePaymentRequest(
            reversedPayment.Payment.Id, "Correction", Guid.NewGuid().ToString()));

        // Net paid = 4000 (the reversed 3000 excluded) -> due = 5000.
        var details = await CreateStudentService(context).GetDetailsAsync(seed.StudentId);
        Assert.Equal(4_000L, details.NetPaidAmount);
        Assert.Equal(5_000L, details.DueAmount);

        // 5001 exceeds the recalculated due and is rejected without allocating.
        await Assert.ThrowsAsync<DomainException>(() => service.RecordPaymentAsync(
            new RecordPaymentRequest(seed.StudentId, seed.BranchId, 5_001L, Guid.NewGuid().ToString())));

        var final = await service.RecordPaymentAsync(new RecordPaymentRequest(
            seed.StudentId, seed.BranchId, 5_000L, Guid.NewGuid().ToString()));
        Assert.True(final.IsNew);
        Assert.Equal($"{seed.BranchCode}0000003", final.Payment.ReceiptNo);

        var after = await CreateStudentService(context).GetDetailsAsync(seed.StudentId);
        Assert.Equal(9_000L, after.NetPaidAmount);
        Assert.Equal(0L, after.DueAmount);
    }
}
