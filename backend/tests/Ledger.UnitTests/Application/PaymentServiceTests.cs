using Ledger.Application.Common.Exceptions;
using Ledger.Application.Common.Interfaces;
using Ledger.Application.Payments;
using Ledger.Application.Persistence;
using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Common;
using Ledger.Domain.Entities;
using Ledger.Domain.Enums;

namespace Ledger.UnitTests.Application;

public class PaymentServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public bool InsideTransaction { get; private set; }
        public int SaveChangesCallCount { get; private set; }
        public bool TransactionCommitted { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveChangesCallCount++;
            return Task.FromResult(1);
        }

        public async Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default)
        {
            InsideTransaction = true;
            try
            {
                var result = await action(cancellationToken);
                TransactionCommitted = true;
                return result;
            }
            finally
            {
                InsideTransaction = false;
            }
        }
    }

    private sealed class FakeReceiptNumberAllocator : IReceiptNumberAllocator
    {
        private readonly FakeUnitOfWork _unitOfWork;

        public FakeReceiptNumberAllocator(FakeUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public long Next { get; set; } = 41;
        public int CallCount { get; private set; }
        public bool AlwaysCalledInsideTransaction { get; private set; } = true;

        public Task<long> AllocateNextAsync(Guid branchId, CancellationToken cancellationToken = default)
        {
            CallCount++;
            AlwaysCalledInsideTransaction &= _unitOfWork.InsideTransaction;
            return Task.FromResult(Next);
        }
    }

    private sealed class FakeEnrollmentRepository : IEnrollmentRepository
    {
        public Dictionary<Guid, Enrollment> Enrollments { get; } = new();

        public Task<Enrollment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Enrollments.TryGetValue(id, out var enrollment) ? enrollment : null);

        public Task AddAsync(Enrollment enrollment, CancellationToken cancellationToken = default)
        {
            Enrollments[enrollment.Id] = enrollment;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<Enrollment>> ListByStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Enrollment>>(
                Enrollments.Values.Where(e => e.StudentId == studentId).ToList());

        public Task<(IReadOnlyList<Enrollment> Items, int TotalCount)> ListAsync(
            Guid? studentId,
            Guid? branchId,
            Ledger.Domain.Enums.EnrollmentStatus? status,
            int skip,
            int take,
            CancellationToken cancellationToken = default)
            => Task.FromResult<(IReadOnlyList<Enrollment>, int)>((
                Enrollments.Values.ToList(), Enrollments.Count));
    }

    private sealed class FakePaymentRepository : IPaymentRepository
    {
        public Dictionary<Guid, Payment> Payments { get; } = new();
        public List<PaymentReversal> Reversals { get; } = new();

        public Task<Payment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Payments.TryGetValue(id, out var payment) ? payment : null);

        public Task AddAsync(Payment payment, CancellationToken cancellationToken = default)
        {
            Payments[payment.Id] = payment;
            return Task.CompletedTask;
        }

        public Task AddReversalAsync(PaymentReversal reversal, CancellationToken cancellationToken = default)
        {
            Reversals.Add(reversal);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<Payment>> ListByEnrollmentAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Payment>>(
                Payments.Values.Where(p => p.EnrollmentId == enrollmentId).ToList());

        public Task<long> GetNetPaidAmountAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
            => Task.FromResult(Payments.Values
                .Where(p => p.EnrollmentId == enrollmentId && !p.IsReversed)
                .Sum(p => p.Amount));

        public Task<IReadOnlyList<Payment>> GetByBranchAndPaidAtUtcRangeAsync(
            Guid branchId,
            DateTimeOffset fromUtcInclusive,
            DateTimeOffset toUtcExclusive,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Payment>>(Payments.Values
                .Where(p => p.BranchId == branchId
                    && p.PaidAtUtc >= fromUtcInclusive
                    && p.PaidAtUtc < toUtcExclusive)
                .ToList());
    }

    private sealed class Fixture
    {
        public FakeUnitOfWork UnitOfWork { get; } = new();
        public FakeEnrollmentRepository Enrollments { get; } = new();
        public FakePaymentRepository Payments { get; } = new();
        public FakeReceiptNumberAllocator Allocator { get; }
        public PaymentService Service { get; }
        public Guid BranchId { get; } = Guid.NewGuid();
        public Guid StudentId { get; } = Guid.NewGuid();

        public Fixture()
        {
            Allocator = new FakeReceiptNumberAllocator(UnitOfWork);
            Service = new PaymentService(
                Enrollments, Payments, Allocator, UnitOfWork, new FakeClock());
        }

        public Enrollment AddEnrollment(bool cancelled = false)
        {
            var enrollment = Enrollment.Create(StudentId, BranchId, Now);
            enrollment.AddCourse(Guid.NewGuid(), 10000L);
            if (cancelled)
            {
                enrollment.Cancel(Now.AddDays(1));
            }

            Enrollments.Enrollments[enrollment.Id] = enrollment;
            return enrollment;
        }
    }

    [Fact]
    public async Task RecordPayment_AllocatesReceiptInsideTransactionAndPersistsPayment()
    {
        var fixture = new Fixture();
        var enrollment = fixture.AddEnrollment();

        var payment = await fixture.Service.RecordPaymentAsync(new RecordPaymentRequest(
            enrollment.Id, fixture.BranchId, 4000L, PaymentMethod.Cash, "cashier-1"));

        Assert.Equal(41L, payment.ReceiptNumber);
        Assert.Equal(4000L, payment.Amount);
        Assert.Equal(enrollment.Id, payment.EnrollmentId);
        Assert.Equal(fixture.BranchId, payment.BranchId);
        Assert.Equal(Now, payment.PaidAtUtc);
        Assert.Equal(1, fixture.Allocator.CallCount);
        Assert.True(fixture.Allocator.AlwaysCalledInsideTransaction);
        Assert.True(fixture.UnitOfWork.TransactionCommitted);
        Assert.True(fixture.Payments.Payments.ContainsKey(payment.Id));
    }

    [Fact]
    public async Task RecordPayment_BranchMismatch_DoesNotAllocateReceiptNumber()
    {
        var fixture = new Fixture();
        var enrollment = fixture.AddEnrollment();

        await Assert.ThrowsAsync<DomainException>(() => fixture.Service.RecordPaymentAsync(
            new RecordPaymentRequest(enrollment.Id, Guid.NewGuid(), 4000L, PaymentMethod.Cash, "cashier-1")));

        Assert.Equal(0, fixture.Allocator.CallCount);
        Assert.Empty(fixture.Payments.Payments);
    }

    [Fact]
    public async Task RecordPayment_CancelledEnrollment_IsRejectedWithoutAllocating()
    {
        var fixture = new Fixture();
        var enrollment = fixture.AddEnrollment(cancelled: true);

        await Assert.ThrowsAsync<DomainException>(() => fixture.Service.RecordPaymentAsync(
            new RecordPaymentRequest(enrollment.Id, fixture.BranchId, 4000L, PaymentMethod.Cash, "cashier-1")));

        Assert.Equal(0, fixture.Allocator.CallCount);
        Assert.Empty(fixture.Payments.Payments);
    }

    [Fact]
    public async Task RecordPayment_NonPositiveAmount_IsRejectedBeforeTransaction()
    {
        var fixture = new Fixture();
        var enrollment = fixture.AddEnrollment();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => fixture.Service.RecordPaymentAsync(
            new RecordPaymentRequest(enrollment.Id, fixture.BranchId, 0L, PaymentMethod.Cash, "cashier-1")));

        Assert.Equal(0, fixture.Allocator.CallCount);
        Assert.False(fixture.UnitOfWork.TransactionCommitted);
    }

    [Fact]
    public async Task RecordPayment_MissingEnrollment_ThrowsAndDoesNotAllocate()
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<NotFoundException>(() => fixture.Service.RecordPaymentAsync(
            new RecordPaymentRequest(Guid.NewGuid(), fixture.BranchId, 100L, PaymentMethod.Cash, "cashier-1")));

        Assert.Equal(0, fixture.Allocator.CallCount);
    }

    [Fact]
    public async Task ReversePayment_CreatesFullReversalWithoutTouchingPaymentAmount()
    {
        var fixture = new Fixture();
        var payment = new Payment(
            Guid.NewGuid(), fixture.BranchId, Guid.NewGuid(),
            receiptNumber: 7L, amount: 6000L, PaymentMethod.Cash, Now, "cashier-1");
        fixture.Payments.Payments[payment.Id] = payment;

        var reversal = await fixture.Service.ReversePaymentAsync(
            new ReversePaymentRequest(payment.Id, "Entered twice", "manager-1"));

        Assert.Equal(6000L, reversal.Amount);
        Assert.Equal(payment.Id, reversal.PaymentId);
        Assert.True(payment.IsReversed);
        Assert.Equal(6000L, payment.Amount); // original payment unchanged
        Assert.Single(fixture.Payments.Reversals);
    }

    [Fact]
    public async Task ReversePayment_SecondReversal_IsRejected()
    {
        var fixture = new Fixture();
        var payment = new Payment(
            Guid.NewGuid(), fixture.BranchId, Guid.NewGuid(),
            receiptNumber: 8L, amount: 6000L, PaymentMethod.Cash, Now, "cashier-1");
        fixture.Payments.Payments[payment.Id] = payment;

        await fixture.Service.ReversePaymentAsync(
            new ReversePaymentRequest(payment.Id, "First reversal", "manager-1"));

        await Assert.ThrowsAsync<DomainException>(() => fixture.Service.ReversePaymentAsync(
            new ReversePaymentRequest(payment.Id, "Second reversal attempt", "manager-1")));

        Assert.Single(fixture.Payments.Reversals);
    }
}
