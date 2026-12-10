using Ledger.Application.Payments;
using Ledger.Domain.Common;
using Ledger.Domain.Entities;
using Ledger.Infrastructure.Common;
using Ledger.Infrastructure.Persistence;
using Ledger.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;

using Ledger.Application.Common.Exceptions;

namespace Ledger.IntegrationTests;

/// <summary>
/// Live-PostgreSQL tests for the gapless receipt counter, the migration,
/// payment immutability, concurrent reversals, and idempotency. They
/// require a disposable test database (migrations are applied
/// automatically) and no-op unless LEDGER_TEST_CONNECTION_STRING is set.
/// Filter with: dotnet test --filter "Category=LivePostgreSQL"
/// </summary>
[Trait("Category", "LivePostgreSQL")]
public class ReceiptCounterIntegrationTests
{
    private sealed record SeededBranch(Guid BranchId, Guid StudentId, string Code);

    private static string? GetConnectionStringOrNull()
    {
        var connectionString = TestDb.ConnectionString;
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

    private static string RandomBranchCode()
        => (Math.Abs(Guid.NewGuid().GetHashCode()) % 1000).ToString("D3");

    private static async Task<SeededBranch> SeedBranchAsync(string connectionString)
    {
        var now = DateTimeOffset.UtcNow;

        // Branch codes are CHAR(3): retry with a fresh random code if the
        // 17k code space collides with an earlier test's branch.
        for (var attempt = 0; attempt < 25; attempt++)
        {
            var code = RandomBranchCode();
            var branch = Branch.Create("Test Branch", code);
            var program = Ledger.Domain.Entities.Program.Create("Test Program", now);
            var course = Course.Create(program.Id, "Test Course", 10_000L);
            var student = Student.Admit(branch.Id, program.Id, "Test Student", "01700000000", 0m, [course], now);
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
                return new SeededBranch(branch.Id, student.Id, code);
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                // Code collision: clear tracked entities and retry.
                context.ChangeTracker.Clear();
                if (attempt == 24) throw;
            }
        }

        throw new InvalidOperationException("Could not allocate a unique 3-char branch code.");
    }

    private static bool IsUniqueViolation(DbUpdateException ex)
        => ex.InnerException is PostgresException { SqlState: "23505" };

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
            seed.StudentId, seed.BranchId, 5_000L, Guid.NewGuid().ToString()));
        var second = await service.RecordPaymentAsync(new RecordPaymentRequest(
            seed.StudentId, seed.BranchId, 4_000L, Guid.NewGuid().ToString()));

        Assert.True(first.IsNew && second.IsNew);
        Assert.Equal($"{seed.Code}0000001", first.Payment.ReceiptNo);
        Assert.Equal($"{seed.Code}0000002", second.Payment.ReceiptNo);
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
            var sequence = await new ReceiptNumberAllocator(context)
                .AllocateNextAsync(seed.BranchId);
            Assert.Equal(1L, sequence);

            context.Payments.Add(new Payment(
                Guid.NewGuid(), seed.StudentId, seed.BranchId,
                Payment.FormatReceiptNo(seed.Code, sequence), 1_000L, now, Guid.NewGuid().ToString()));
            await context.SaveChangesAsync();

            await transaction.RollbackAsync();
        }

        // The next allocation reuses the rolled-back number: still gapless.
        await using (var context = CreateContext(connectionString))
        {
            await using var transaction = await context.Database.BeginTransactionAsync();
            var sequence = await new ReceiptNumberAllocator(context)
                .AllocateNextAsync(seed.BranchId);
            Assert.Equal(1L, sequence);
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
            var result = await CreatePaymentService(context).RecordPaymentAsync(
                new RecordPaymentRequest(
                    seed.StudentId, seed.BranchId, 5_000L, Guid.NewGuid().ToString()));
            paymentId = result.Payment.Id;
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
            var result = await CreatePaymentService(context).RecordPaymentAsync(
                new RecordPaymentRequest(
                    seed.StudentId, seed.BranchId, 5_000L, Guid.NewGuid().ToString()));
            paymentId = result.Payment.Id;
        }

        async Task<bool> TryReverseAsync()
        {
            await using var context = CreateContext(connectionString);
            try
            {
                await CreatePaymentService(context).ReversePaymentAsync(
                    new ReversePaymentRequest(paymentId, "Concurrent reversal", Guid.NewGuid().ToString()));
                return true;
            }
            catch (Exception ex) when (ex is DomainException or DbUpdateException or ConflictException)
            {
                // Loser paths: already-reversed conflict/domain guard or the unique
                // indexes on payment_reversals (PostgreSQL, 23505).
                return false;
            }
        }

        var results = await Task.WhenAll(TryReverseAsync(), TryReverseAsync());
        Assert.Single(results, succeeded => succeeded);

        await using var verify = CreateContext(connectionString);
        Assert.Equal(1, await verify.PaymentReversals.CountAsync(r => r.PaymentId == paymentId));
    }

    [Fact]
    public async Task DuplicateIdempotencyKey_ReplaysWithoutBurningReceiptNumber()
    {
        var connectionString = GetConnectionStringOrNull();
        if (connectionString is null)
        {
            return;
        }
        var seed = await SeedBranchAsync(connectionString);
        var key = Guid.NewGuid().ToString();

        await using var context = CreateContext(connectionString);
        var service = CreatePaymentService(context);

        var first = await service.RecordPaymentAsync(
            new RecordPaymentRequest(seed.StudentId, seed.BranchId, 1_000L, key));
        var replay = await service.RecordPaymentAsync(
            new RecordPaymentRequest(seed.StudentId, seed.BranchId, 1_000L, key));
        var next = await service.RecordPaymentAsync(new RecordPaymentRequest(
            seed.StudentId, seed.BranchId, 1_000L, Guid.NewGuid().ToString()));

        Assert.True(first.IsNew);
        Assert.False(replay.IsNew);
        Assert.Equal(first.Payment.Id, replay.Payment.Id);
        // The replay must not burn a receipt number: next payment is #2.
        Assert.Equal($"{seed.Code}0000002", next.Payment.ReceiptNo);
        Assert.Equal(2, await context.Payments.CountAsync(p => p.StudentId == seed.StudentId));
    }
}
