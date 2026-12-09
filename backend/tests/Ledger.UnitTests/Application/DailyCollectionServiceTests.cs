using Ledger.Application.Common.Exceptions;
using Ledger.Application.Persistence.Repositories;
using Ledger.Application.Reports;
using Ledger.Domain.Entities;

namespace Ledger.UnitTests.Application;

public class DailyCollectionServiceTests
{
    private static readonly DateTimeOffset DhakaStartUtc = new(2026, 12, 8, 18, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly DhakaDate = new(2026, 12, 9);
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid StudentId = Guid.NewGuid();

    private sealed class FakeBranchRepository : IBranchRepository
    {
        public HashSet<Guid> Ids { get; } = new();

        public Task<Branch?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Ids.Contains(id) ? Branch.Create("Dhaka", "123") : null);

        public Task AddAsync(Branch branch, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<(IReadOnlyList<Branch> Items, int TotalCount)> ListAsync(
            int skip, int take, CancellationToken cancellationToken = default)
            => Task.FromResult<(IReadOnlyList<Branch>, int)>(([], 0));
    }

    private sealed class FakePaymentRepository : IPaymentRepository
    {
        public List<Payment> Payments { get; } = new();
        public DateTimeOffset? CapturedFrom { get; private set; }
        public DateTimeOffset? CapturedToExclusive { get; private set; }

        public Task<Payment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Payments.FirstOrDefault(p => p.Id == id));

        public Task<Payment?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default)
            => Task.FromResult(Payments.FirstOrDefault(p => p.IdempotencyKey == idempotencyKey));

        public Task<PaymentReversal?> GetByPaymentIdAsync(Guid paymentId, CancellationToken cancellationToken = default)
            => Task.FromResult<PaymentReversal?>(null);

        public Task<PaymentReversal?> GetReversalByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default)
            => Task.FromResult<PaymentReversal?>(null);

        public Task AddAsync(Payment payment, CancellationToken cancellationToken = default)
        {
            Payments.Add(payment);
            return Task.CompletedTask;
        }

        public Task AddReversalAsync(PaymentReversal reversal, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<IReadOnlyList<Payment>> ListByStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Payment>>(Payments.Where(p => p.StudentId == studentId).ToList());


        public Task<IReadOnlyList<Ledger.Application.Students.PaymentHistoryItem>> ListHistoryByStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Ledger.Application.Students.PaymentHistoryItem>>([]);
        public Task<long> GetNetPaidAmountByStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
            => Task.FromResult(Payments.Where(p => p.StudentId == studentId && !p.IsReversed).Sum(p => p.Amount));

        public Task<IReadOnlyList<Payment>> GetByBranchAndReceivedAtUtcRangeAsync(
            Guid branchId,
            DateTimeOffset fromUtcInclusive,
            DateTimeOffset toUtcExclusive,
            CancellationToken cancellationToken = default)
        {
            CapturedFrom = fromUtcInclusive;
            CapturedToExclusive = toUtcExclusive;
            return Task.FromResult<IReadOnlyList<Payment>>(Payments
                .Where(p => p.BranchId == branchId && p.ReceivedAtUtc >= fromUtcInclusive && p.ReceivedAtUtc < toUtcExclusive)
                .ToList());
        }
    }

    private static long _receiptSequence;

    private static Payment CreatePayment(long amount, DateTimeOffset receivedAtUtc)
    {
        _receiptSequence++;
        return new Payment(
            Guid.NewGuid(), StudentId, BranchId,
            Payment.FormatReceiptNo("123", _receiptSequence),
            amount, receivedAtUtc, Guid.NewGuid().ToString());
    }

    private static (DailyCollectionService Service, FakePaymentRepository Payments) CreateFixture()
    {
        var branches = new FakeBranchRepository();
        branches.Ids.Add(BranchId);
        var payments = new FakePaymentRepository();
        return (new DailyCollectionService(branches, payments), payments);
    }

    [Fact]
    public async Task Get_UsesDhakaMidnightUtcRange_AndExcludesReversalsFromTotals()
    {
        var (service, payments) = CreateFixture();

        // Exactly at Dhaka midnight (2026-12-08T18:00Z): inside the day.
        payments.Payments.Add(CreatePayment(5000L, DhakaStartUtc));
        payments.Payments.Add(CreatePayment(3000L, DhakaStartUtc.AddHours(5)));

        var reversed = CreatePayment(2000L, DhakaStartUtc.AddHours(6));
        PaymentReversal.CreateForPayment(reversed, "Wrong amount", Guid.NewGuid().ToString(), DhakaStartUtc.AddHours(7));
        payments.Payments.Add(reversed);

        // Just before Dhaka midnight (previous business day): excluded by the range.
        payments.Payments.Add(CreatePayment(999L, DhakaStartUtc.AddTicks(-1)));

        var result = await service.GetAsync(BranchId, DhakaDate);

        Assert.Equal(DhakaStartUtc, payments.CapturedFrom);
        Assert.Equal(DhakaStartUtc.AddDays(1), payments.CapturedToExclusive);

        Assert.Equal(8000L, result.TotalCollectedAmount);
        Assert.Equal(2, result.PostedCount);
        Assert.Equal(1, result.ReversedCount);
        Assert.Equal(2000L, result.ReversedAmount);
        Assert.Equal(3, result.Payments.Count);
    }

    [Fact]
    public async Task Get_UnknownBranch_ThrowsNotFound()
    {
        var (service, _) = CreateFixture();

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.GetAsync(Guid.NewGuid(), DhakaDate));
    }
}
