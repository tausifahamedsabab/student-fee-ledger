using Ledger.Application.Common.Exceptions;
using Ledger.Application.Common.Interfaces;
using Ledger.Application.Payments;
using Ledger.Application.Persistence;
using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Common;
using Ledger.Domain.Entities;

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

    private sealed class FakeStudentRepository : IStudentRepository
    {
        public Dictionary<Guid, Student> Students { get; } = new();

        public Task<Student?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Students.TryGetValue(id, out var s) ? s : null);

        public Task<Student?> LockByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => GetByIdAsync(id, cancellationToken);

        public Task AddAsync(Student student, CancellationToken cancellationToken = default)
        {
            Students[student.Id] = student;
            return Task.CompletedTask;
        }

        public Task<(IReadOnlyList<Ledger.Application.Students.StudentListItemDto> Items, int TotalCount)> SearchListAsync(
            Guid? branchId, Guid? programId, string? searchTerm, int skip, int take,
            CancellationToken cancellationToken = default)
            => Task.FromResult<(IReadOnlyList<Ledger.Application.Students.StudentListItemDto>, int)>((
                [], Students.Count));

        public Task<IReadOnlyList<Ledger.Application.Reports.BranchDueProgramResult>> GetBranchDueProgramsAsync(
            Guid branchId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Ledger.Application.Reports.BranchDueProgramResult>>([]);
    }

    private sealed class FakeBranchRepository : IBranchRepository
    {
        public Dictionary<Guid, Branch> Branches { get; } = new();

        public Task<Branch?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Branches.TryGetValue(id, out var b) ? b : null);

        public Task AddAsync(Branch branch, CancellationToken cancellationToken = default)
        {
            Branches[branch.Id] = branch;
            return Task.CompletedTask;
        }

        public Task<(IReadOnlyList<Branch> Items, int TotalCount)> ListAsync(
            int skip, int take, CancellationToken cancellationToken = default)
            => Task.FromResult<(IReadOnlyList<Branch>, int)>((
                Branches.Values.ToList(), Branches.Count));
    }

    private sealed class FakePaymentRepository : IPaymentRepository
    {
        public Dictionary<Guid, Payment> Payments { get; } = new();
        public List<PaymentReversal> Reversals { get; } = new();

        public Task<Payment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Payments.TryGetValue(id, out var p) ? p : null);

        public Task<Payment?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default)
            => Task.FromResult(Payments.Values.FirstOrDefault(p => p.IdempotencyKey == idempotencyKey));

        /// <summary>
        /// When true, the first idempotency-key lookup misses (simulating a
        /// concurrent winner that has not committed yet); later lookups see it.
        /// </summary>
        public bool HideReversalOnFirstLookup { get; set; }
        public int ReversalKeyLookupCount { get; private set; }

        public Task<PaymentReversal?> GetByPaymentIdAsync(Guid paymentId, CancellationToken cancellationToken = default)
            => Task.FromResult(Reversals.FirstOrDefault(r => r.PaymentId == paymentId));

        public Task<PaymentReversal?> GetReversalByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default)
        {
            ReversalKeyLookupCount++;
            if (HideReversalOnFirstLookup && ReversalKeyLookupCount == 1)
            {
                return Task.FromResult<PaymentReversal?>(null);
            }

            return Task.FromResult(Reversals.FirstOrDefault(r => r.IdempotencyKey == idempotencyKey));
        }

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

        public Task<IReadOnlyList<Payment>> ListByStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Payment>>(
                Payments.Values.Where(p => p.StudentId == studentId).ToList());

        public Task<IReadOnlyList<Ledger.Application.Students.PaymentHistoryItem>> ListHistoryByStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Ledger.Application.Students.PaymentHistoryItem>>([]);

        public Task<long> GetNetPaidAmountByStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
            => Task.FromResult(Payments.Values
                .Where(p => p.StudentId == studentId && !p.IsReversed)
                .Sum(p => p.Amount));

        public Task<IReadOnlyList<Ledger.Application.Reports.DailyReversalItem>> GetReversalsByBranchAndReversedAtRangeAsync(
            Guid branchId, DateTimeOffset fromUtcInclusive, DateTimeOffset toUtcExclusive,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Ledger.Application.Reports.DailyReversalItem>>([]);

        public Task<IReadOnlyList<Payment>> GetByBranchAndReceivedAtUtcRangeAsync(
            Guid branchId, DateTimeOffset fromUtcInclusive, DateTimeOffset toUtcExclusive,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Payment>>(Payments.Values
                .Where(p => p.BranchId == branchId
                    && p.ReceivedAtUtc >= fromUtcInclusive
                    && p.ReceivedAtUtc < toUtcExclusive)
                .ToList());
    }

    private sealed class Fixture
    {
        public FakeUnitOfWork UnitOfWork { get; } = new();
        public FakeStudentRepository Students { get; } = new();
        public FakeBranchRepository Branches { get; } = new();
        public FakePaymentRepository Payments { get; } = new();
        public FakeReceiptNumberAllocator Allocator { get; }
        public PaymentService Service { get; }
        public Branch Branch { get; }

        public Fixture()
        {
            Branch = Branch.Create("Dhaka Main", "123");
            Branches.Branches[Branch.Id] = Branch;
            Allocator = new FakeReceiptNumberAllocator(UnitOfWork);
            Service = new PaymentService(Students, Branches, Payments, Allocator, UnitOfWork, new FakeClock());
        }

        /// <summary>Student whose total payable is 9000 (10000 fee, 10% discount).</summary>
        public Student AddStudent(long courseFee = 10000L, decimal discountPercent = 10m)
        {
            var programId = Guid.NewGuid();
            var course = Course.Create(programId, "Mathematics", courseFee);
            var student = Student.Admit(Branch.Id, programId, "Karim", "01812345678", discountPercent, [course], Now);
            Students.Students[student.Id] = student;
            return student;
        }
    }

    [Fact]
    public async Task RecordPayment_AllocatesFormattedReceiptInsideTransaction()
    {
        var fixture = new Fixture();
        var student = fixture.AddStudent();

        var result = await fixture.Service.RecordPaymentAsync(new RecordPaymentRequest(
            student.Id, fixture.Branch.Id, 4000L, Guid.NewGuid().ToString()));

        Assert.True(result.IsNew);
        Assert.Equal("1230000041", result.Payment.ReceiptNo);
        Assert.Equal(4000L, result.Payment.Amount);
        Assert.Equal(student.Id, result.Payment.StudentId);
        Assert.Equal(student.Id, result.Student.Id);
        Assert.Equal("123", result.Branch.Code);
        Assert.Equal(4000L, result.TotalPaid);
        Assert.Equal(5000L, result.DueAmount); // payable 9000 - paid 4000
        Assert.Equal(Now, result.Payment.ReceivedAtUtc);
        Assert.Equal(1, fixture.Allocator.CallCount);
        Assert.True(fixture.Allocator.AlwaysCalledInsideTransaction);
        Assert.True(fixture.UnitOfWork.TransactionCommitted);
        Assert.Contains(result.Payment.Id, fixture.Payments.Payments.Keys);
    }

    [Fact]
    public async Task RecordPayment_AmountExceedingDue_IsRejectedWithoutAllocating()
    {
        var fixture = new Fixture();
        var student = fixture.AddStudent(); // payable 9000

        await Assert.ThrowsAsync<DomainException>(() => fixture.Service.RecordPaymentAsync(
            new RecordPaymentRequest(student.Id, fixture.Branch.Id, 9001L, Guid.NewGuid().ToString())));

        Assert.Equal(0, fixture.Allocator.CallCount);
        Assert.Empty(fixture.Payments.Payments);
    }

    [Fact]
    public async Task RecordPayment_DueAccountsForExistingPaymentsAndReversals()
    {
        var fixture = new Fixture();
        var student = fixture.AddStudent(); // payable 9000

        var first = new Payment(Guid.NewGuid(), student.Id, fixture.Branch.Id, "1230000001", 8000L, Now, Guid.NewGuid().ToString());
        var reversed = new Payment(Guid.NewGuid(), student.Id, fixture.Branch.Id, "1230000002", 2000L, Now, Guid.NewGuid().ToString());
        PaymentReversal.CreateForPayment(reversed, "Mistake", Guid.NewGuid().ToString(), Now);
        fixture.Payments.Payments[first.Id] = first;
        fixture.Payments.Payments[reversed.Id] = reversed;
        // Net paid = 8000, due = 1000. Paying 1001 must fail; 1000 must pass.
        await Assert.ThrowsAsync<DomainException>(() => fixture.Service.RecordPaymentAsync(
            new RecordPaymentRequest(student.Id, fixture.Branch.Id, 1001L, Guid.NewGuid().ToString())));
        Assert.Equal(0, fixture.Allocator.CallCount);

        var ok = await fixture.Service.RecordPaymentAsync(
            new RecordPaymentRequest(student.Id, fixture.Branch.Id, 1000L, Guid.NewGuid().ToString()));
        Assert.True(ok.IsNew);
        Assert.Equal(1, fixture.Allocator.CallCount);
    }

    [Fact]
    public async Task RecordPayment_UnknownBranch_ThrowsNotFoundWithoutAllocating()
    {
        var fixture = new Fixture();
        var student = fixture.AddStudent();

        // The cashier's branch (request.BranchId) must exist; allocation uses
        // it even when the student belongs to another branch (covered by the
        // integration cashier-branch test).
        await Assert.ThrowsAsync<NotFoundException>(() => fixture.Service.RecordPaymentAsync(
            new RecordPaymentRequest(student.Id, Guid.NewGuid(), 100L, Guid.NewGuid().ToString())));

        Assert.Equal(0, fixture.Allocator.CallCount);
        Assert.Empty(fixture.Payments.Payments);
    }

    [Fact]
    public async Task RecordPayment_MissingStudent_ThrowsNotFoundWithoutAllocating()
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<NotFoundException>(() => fixture.Service.RecordPaymentAsync(
            new RecordPaymentRequest(Guid.NewGuid(), fixture.Branch.Id, 100L, Guid.NewGuid().ToString())));

        Assert.Equal(0, fixture.Allocator.CallCount);
    }

    [Fact]
    public async Task RecordPayment_MissingIdempotencyKey_IsValidationError()
    {
        var fixture = new Fixture();
        var student = fixture.AddStudent();

        await Assert.ThrowsAsync<ValidationException>(() => fixture.Service.RecordPaymentAsync(
            new RecordPaymentRequest(student.Id, fixture.Branch.Id, 100L, " ")));
        Assert.Equal(0, fixture.Allocator.CallCount);
    }

    [Fact]
    public async Task RecordPayment_IdempotentReplay_ReturnsOriginalWithoutAllocating()
    {
        var fixture = new Fixture();
        var student = fixture.AddStudent();
        var key = Guid.NewGuid().ToString();

        var first = await fixture.Service.RecordPaymentAsync(
            new RecordPaymentRequest(student.Id, fixture.Branch.Id, 1000L, key));
        var replay = await fixture.Service.RecordPaymentAsync(
            new RecordPaymentRequest(student.Id, fixture.Branch.Id, 1000L, key));

        Assert.True(first.IsNew);
        Assert.False(replay.IsNew);
        Assert.Equal(first.Payment.Id, replay.Payment.Id);
        Assert.Equal(first.Payment.ReceiptNo, replay.Payment.ReceiptNo);
        Assert.Equal(1000L, replay.TotalPaid);
        Assert.Equal(8000L, replay.DueAmount);
        Assert.Equal(student.Id, replay.Student.Id);
        Assert.Equal(1, fixture.Allocator.CallCount);
        Assert.Single(fixture.Payments.Payments);
    }

    [Fact]
    public async Task RecordPayment_SameKeyDifferentPayload_IsConflict()
    {
        var fixture = new Fixture();
        var student = fixture.AddStudent();
        var key = Guid.NewGuid().ToString();
        await fixture.Service.RecordPaymentAsync(
            new RecordPaymentRequest(student.Id, fixture.Branch.Id, 1000L, key));

        await Assert.ThrowsAsync<ConflictException>(() => fixture.Service.RecordPaymentAsync(
            new RecordPaymentRequest(student.Id, fixture.Branch.Id, 2000L, key)));
    }

    [Fact]
    public async Task ReversePayment_CreatesFullReversalWithoutTouchingPaymentAmount()
    {
        var fixture = new Fixture();
        var student = fixture.AddStudent();
        var payment = new Payment(
            Guid.NewGuid(), student.Id, fixture.Branch.Id, "1230000007", 6000L, Now, Guid.NewGuid().ToString());
        fixture.Payments.Payments[payment.Id] = payment;

        var result = await fixture.Service.ReversePaymentAsync(
            new ReversePaymentRequest(payment.Id, "Entered twice", Guid.NewGuid().ToString()));

        Assert.True(result.IsNew);
        Assert.Equal(payment.Id, result.Reversal.PaymentId);
        Assert.True(payment.IsReversed);
        Assert.Equal(6000L, payment.Amount); // original payment unchanged
        Assert.Single(fixture.Payments.Reversals);
    }

    [Fact]
    public async Task ReversePayment_SecondReversal_IsRejected()
    {
        var fixture = new Fixture();
        var student = fixture.AddStudent();
        var payment = new Payment(
            Guid.NewGuid(), student.Id, fixture.Branch.Id, "1230000008", 6000L, Now, Guid.NewGuid().ToString());
        fixture.Payments.Payments[payment.Id] = payment;

        await fixture.Service.ReversePaymentAsync(
            new ReversePaymentRequest(payment.Id, "First reversal", Guid.NewGuid().ToString()));
        await Assert.ThrowsAsync<ConflictException>(() => fixture.Service.ReversePaymentAsync(
            new ReversePaymentRequest(payment.Id, "Second reversal attempt", Guid.NewGuid().ToString())));

        Assert.Single(fixture.Payments.Reversals);
    }

    [Fact]
    public async Task ReversePayment_ConcurrentDuplicateWinnerCommittedAfterPreCheck_ReplaysWinner()
    {
        // Regression test for the CI failure in run 48388711397: the loser
        // passes the idempotency pre-check (winner not yet committed), then
        // loads the payment AFTER the winner committed. The service must
        // look the reversal up again by key and replay it, not reject with
        // "already been reversed".
        var fixture = new Fixture();
        var student = fixture.AddStudent();
        var payment = new Payment(
            Guid.NewGuid(), student.Id, fixture.Branch.Id, "1230000009", 6000L, Now, Guid.NewGuid().ToString());
        fixture.Payments.Payments[payment.Id] = payment;

        // Winner reverses (in the fake's store) with the shared key.
        var sharedKey = Guid.NewGuid().ToString();
        var winner = PaymentReversal.CreateForPayment(payment, "Winner reversal", sharedKey, Now);
        fixture.Payments.Reversals.Add(winner);

        // ...but the loser's first key lookup misses it (winner not yet
        // visible), exactly the interleaving that failed in CI.
        fixture.Payments.HideReversalOnFirstLookup = true;

        var result = await fixture.Service.ReversePaymentAsync(
            new ReversePaymentRequest(payment.Id, "Loser reversal", sharedKey));

        Assert.False(result.IsNew);
        Assert.Equal(winner.Id, result.Reversal.Id);
        Assert.Single(fixture.Payments.Reversals);
        Assert.True(fixture.Payments.ReversalKeyLookupCount >= 1);
    }

    [Fact]
    public async Task ReversePayment_RacedByDifferentKey_StillRejectsAlreadyReversed()
    {
        // Same interleaving, but the winner used a DIFFERENT key: the loser
        // must still be rejected as already-reversed (not replayed).
        var fixture = new Fixture();
        var student = fixture.AddStudent();
        var payment = new Payment(
            Guid.NewGuid(), student.Id, fixture.Branch.Id, "1230000010", 6000L, Now, Guid.NewGuid().ToString());
        fixture.Payments.Payments[payment.Id] = payment;

        var winner = PaymentReversal.CreateForPayment(
            payment, "Winner reversal", Guid.NewGuid().ToString(), Now);
        fixture.Payments.Reversals.Add(winner);
        fixture.Payments.HideReversalOnFirstLookup = true;

        await Assert.ThrowsAsync<ConflictException>(() => fixture.Service.ReversePaymentAsync(
            new ReversePaymentRequest(payment.Id, "Loser reversal", Guid.NewGuid().ToString())));

        Assert.Single(fixture.Payments.Reversals);
    }

    [Fact]
    public async Task ReversePayment_IdempotentReplay_ReturnsOriginalReversal()
    {
        var fixture = new Fixture();
        var student = fixture.AddStudent();
        var payment = new Payment(
            Guid.NewGuid(), student.Id, fixture.Branch.Id, "1230000009", 6000L, Now, Guid.NewGuid().ToString());
        fixture.Payments.Payments[payment.Id] = payment;
        var key = Guid.NewGuid().ToString();

        var first = await fixture.Service.ReversePaymentAsync(
            new ReversePaymentRequest(payment.Id, "Mistake", key));
        var replay = await fixture.Service.ReversePaymentAsync(
            new ReversePaymentRequest(payment.Id, "Mistake", key));

        Assert.True(first.IsNew);
        Assert.False(replay.IsNew);
        Assert.Equal(first.Reversal.Id, replay.Reversal.Id);
        Assert.Single(fixture.Payments.Reversals);
    }
}
