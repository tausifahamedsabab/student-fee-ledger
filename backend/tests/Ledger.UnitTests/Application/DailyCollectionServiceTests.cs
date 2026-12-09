using Ledger.Application.Common.Exceptions;
using Ledger.Application.Persistence.Repositories;
using Ledger.Application.Reports;
using Ledger.Domain.Entities;
using Ledger.Domain.Enums;
using Ledger.Domain.Services;

namespace Ledger.UnitTests.Application;

public class DailyCollectionServiceTests
{
    private static readonly DateTimeOffset DhakaStartUtc = new(2026, 12, 8, 18, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly DhakaDate = new(2026, 12, 9);
    private static readonly Guid BranchId = Guid.NewGuid();

    private sealed class FakeBranchRepository : IBranchRepository
    {
        public HashSet<Guid> Ids { get; } = new();

        public Task<Branch?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Ids.Contains(id)
                ? Branch.Create("Dhaka", "DHK", DhakaStartUtc)
                : null);

        public Task AddAsync(Branch branch, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<(IReadOnlyList<Branch> Items, int TotalCount)> ListAsync(
            bool activeOnly, int skip, int take, CancellationToken cancellationToken = default)
            => Task.FromResult<(IReadOnlyList<Branch>, int)>(([], 0));
    }

    private sealed class FakePaymentRepository : IPaymentRepository
    {
        public List<Payment> Payments { get; } = new();
        public DateTimeOffset? CapturedFrom { get; private set; }
        public DateTimeOffset? CapturedToExclusive { get; private set; }

        public Task<Payment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Payments.FirstOrDefault(p => p.Id == id));

        public Task AddAsync(Payment payment, CancellationToken cancellationToken = default)
        {
            Payments.Add(payment);
            return Task.CompletedTask;
        }

        public Task AddReversalAsync(PaymentReversal reversal, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<IReadOnlyList<Payment>> ListByEnrollmentAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Payment>>(Payments.Where(p => p.EnrollmentId == enrollmentId).ToList());

        public Task<long> GetNetPaidAmountAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
            => Task.FromResult(Payments.Where(p => p.EnrollmentId == enrollmentId && !p.IsReversed).Sum(p => p.Amount));

        public Task<IReadOnlyList<Payment>> GetByBranchAndPaidAtUtcRangeAsync(
            Guid branchId,
            DateTimeOffset fromUtcInclusive,
            DateTimeOffset toUtcExclusive,
            CancellationToken cancellationToken = default)
        {
            CapturedFrom = fromUtcInclusive;
            CapturedToExclusive = toUtcExclusive;
            return Task.FromResult<IReadOnlyList<Payment>>(Payments
                .Where(p => p.BranchId == branchId && p.PaidAtUtc >= fromUtcInclusive && p.PaidAtUtc < toUtcExclusive)
                .ToList());
        }
    }

    private static Payment CreatePayment(long amount, PaymentMethod method, DateTimeOffset paidAtUtc, long receipt)
        => new(Guid.NewGuid(), BranchId, Guid.NewGuid(), receipt, amount, method, paidAtUtc, "cashier-1");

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
        payments.Payments.Add(CreatePayment(5000L, PaymentMethod.Cash, DhakaStartUtc, 1L));
        payments.Payments.Add(CreatePayment(3000L, PaymentMethod.Cash, DhakaStartUtc.AddHours(5), 2L));

        var reversed = CreatePayment(2000L, PaymentMethod.MobileBanking, DhakaStartUtc.AddHours(6), 3L);
        PaymentReversal.CreateForPayment(reversed, "Wrong amount", "manager-1", DhakaStartUtc.AddHours(7));
        payments.Payments.Add(reversed);

        // Just before Dhaka midnight (previous business day): excluded by the range.
        payments.Payments.Add(CreatePayment(999L, PaymentMethod.BankTransfer, DhakaStartUtc.AddTicks(-1), 4L));

        var result = await service.GetAsync(BranchId, DhakaDate);

        Assert.Equal(DhakaDay.StartOfDayUtc(DhakaDate), payments.CapturedFrom);
        Assert.Equal(DhakaDay.EndOfDayUtcExclusive(DhakaDate), payments.CapturedToExclusive);
        Assert.Equal(DhakaStartUtc, payments.CapturedFrom);
        Assert.Equal(DhakaStartUtc.AddDays(1), payments.CapturedToExclusive);

        Assert.Equal(8000L, result.TotalCollectedAmount);
        Assert.Equal(2, result.PostedCount);
        Assert.Equal(1, result.ReversedCount);
        Assert.Equal(2000L, result.ReversedAmount);
        Assert.Equal(3, result.Payments.Count);

        var cash = Assert.Single(result.ByMethod);
        Assert.Equal(PaymentMethod.Cash, cash.Method);
        Assert.Equal(8000L, cash.Amount);
        Assert.Equal(2, cash.Count);
    }

    [Fact]
    public async Task Get_UnknownBranch_ThrowsNotFound()
    {
        var (service, _) = CreateFixture();

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.GetAsync(Guid.NewGuid(), DhakaDate));
    }
}
