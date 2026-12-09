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
/// B9 roadmap scenarios 1–2 with exact parameters, against live PostgreSQL
/// (real DbContexts per concurrent task — no mocks):
/// 1. 50 parallel payments for 50 different students in one branch produce
///    exactly the consecutive receipt numbers 1..50, no gaps/duplicates.
/// 2. 10 parallel payments of 200 against a due of 1000: exactly 5 succeed,
///    5 are rejected, totalPaid ends at 1000 with exactly 5 receipts used.
/// No-ops unless LEDGER_TEST_CONNECTION_STRING is set (CI sets it with a
/// PostgreSQL service container).
/// </summary>
[Trait("Category", "LivePostgreSQL")]
public class RoadmapScenarioTests
{
    private sealed record SeededBranch(Guid BranchId, string Code, IReadOnlyList<Guid> StudentIds);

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

    /// <summary>Seeds one branch with <paramref name="studentCount"/> students on a single course.</summary>
    private static async Task<SeededBranch> SeedBranchWithStudentsAsync(
        string connectionString, int studentCount, long courseFee)
    {
        var now = DateTimeOffset.UtcNow;

        for (var attempt = 0; attempt < 25; attempt++)
        {
            var code = RandomBranchCode();
            var branch = Branch.Create("Roadmap Branch", code);
            var program = Ledger.Domain.Entities.Program.Create("Roadmap Program", now);
            var course = Course.Create(program.Id, "Roadmap Course", courseFee);
            var students = Enumerable.Range(0, studentCount)
                .Select(i => Student.Admit(
                    branch.Id, program.Id, $"Roadmap Student {i}", "01700000000", 0m, [course], now))
                .ToList();
            var counter = BranchReceiptCounter.Create(branch.Id);

            await using var context = CreateContext(connectionString);
            await context.Database.MigrateAsync();
            context.Branches.Add(branch);
            context.Programs.Add(program);
            context.Courses.Add(course);
            foreach (var student in students)
            {
                context.Students.Add(student);
            }

            context.BranchReceiptCounters.Add(counter);
            try
            {
                await context.SaveChangesAsync();
                return new SeededBranch(branch.Id, code, students.Select(s => s.Id).ToList());
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                context.ChangeTracker.Clear();
                if (attempt == 24) throw;
            }
        }

        throw new InvalidOperationException("Could not allocate a unique 3-digit branch code.");
    }

    private static async Task<(bool Ok, Exception? Error, RecordPaymentResult? Result)> TryRecordAsync(
        string connectionString, Guid studentId, Guid branchId, long amount)
    {
        await using var context = CreateContext(connectionString);
        try
        {
            var result = await CreatePaymentService(context).RecordPaymentAsync(
                new RecordPaymentRequest(studentId, branchId, amount, Guid.NewGuid().ToString()));
            return (true, null, result);
        }
        catch (Exception ex)
        {
            return (false, ex, null);
        }
    }

    [Fact]
    public async Task Scenario1_FiftyParallelPaymentsDifferentStudents_ReceiptsExactly1To50()
    {
        var connectionString = GetConnectionStringOrNull();
        if (connectionString is null) return;

        var seed = await SeedBranchWithStudentsAsync(connectionString, studentCount: 50, courseFee: 100_000L);

        var outcomes = await Task.WhenAll(seed.StudentIds.Select(studentId =>
            TryRecordAsync(connectionString, studentId, seed.BranchId, 100L)));

        Assert.All(outcomes, o => Assert.True(o.Ok, o.Error?.ToString()));
        Assert.All(outcomes, o => Assert.True(o.Result!.IsNew));

        var expectedReceipts = Enumerable.Range(1, 50)
            .Select(i => $"{seed.Code}{i:D7}")
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        var actualReceipts = outcomes
            .Select(o => o.Result!.Payment.ReceiptNo)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(expectedReceipts, actualReceipts);
        Assert.Equal(50, actualReceipts.Distinct(StringComparer.Ordinal).Count());

        await using var context = CreateContext(connectionString);
        var counter = await context.BranchReceiptCounters.SingleAsync(c => c.BranchId == seed.BranchId);
        Assert.Equal(50L, counter.LastNumber);
        var payments = await context.Payments
            .Where(p => p.BranchId == seed.BranchId)
            .ToListAsync();
        Assert.Equal(50, payments.Count);
        Assert.All(payments, p => Assert.Equal(seed.BranchId, p.BranchId));

        // Receipt numbering is independent per branch: a second branch
        // starts again at 1 while the first branch stays at 50.
        var seed2 = await SeedBranchWithStudentsAsync(connectionString, studentCount: 5, courseFee: 100_000L);
        var outcomes2 = await Task.WhenAll(seed2.StudentIds.Select(studentId =>
            TryRecordAsync(connectionString, studentId, seed2.BranchId, 100L)));
        Assert.All(outcomes2, o => Assert.True(o.Ok, o.Error?.ToString()));
        var expected2 = Enumerable.Range(1, 5)
            .Select(i => $"{seed2.Code}{i:D7}")
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(expected2, outcomes2
            .Select(o => o.Result!.Payment.ReceiptNo)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray());
        Assert.Equal(5L, (await context.BranchReceiptCounters
            .SingleAsync(c => c.BranchId == seed2.BranchId)).LastNumber);
        Assert.Equal(50L, (await context.BranchReceiptCounters
            .SingleAsync(c => c.BranchId == seed.BranchId)).LastNumber);
    }

    [Fact]
    public async Task Scenario2_TenConcurrentPaymentsOf200AgainstDue1000_ExactlyFiveSucceed()
    {
        var connectionString = GetConnectionStringOrNull();
        if (connectionString is null) return;

        var seed = await SeedBranchWithStudentsAsync(connectionString, studentCount: 1, courseFee: 1000L);
        var studentId = Assert.Single(seed.StudentIds);

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => TryRecordAsync(connectionString, studentId, seed.BranchId, 200L)));

        var successes = outcomes.Where(o => o.Ok).ToList();
        var failures = outcomes.Where(o => !o.Ok).ToList();
        Assert.Equal(5, successes.Count);
        Assert.Equal(5, failures.Count);
        Assert.All(failures, f => Assert.IsAssignableFrom<DomainException>(f.Error));

        // Exactly five receipt numbers consumed, consecutive from 1.
        var expectedReceipts = Enumerable.Range(1, 5)
            .Select(i => $"{seed.Code}{i:D7}")
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        var actualReceipts = successes
            .Select(o => o.Result!.Payment.ReceiptNo)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(expectedReceipts, actualReceipts);

        await using var context = CreateContext(connectionString);
        var counter = await context.BranchReceiptCounters.SingleAsync(c => c.BranchId == seed.BranchId);
        Assert.Equal(5L, counter.LastNumber);
        Assert.Equal(1000L, await new PaymentRepository(context)
            .GetNetPaidAmountByStudentAsync(studentId));

        var details = await CreateStudentService(context).GetDetailsAsync(studentId);
        Assert.Equal(1000L, details.Student.TotalPayable);
        Assert.Equal(1000L, details.NetPaidAmount);
        Assert.Equal(0L, details.DueAmount);
    }
}
