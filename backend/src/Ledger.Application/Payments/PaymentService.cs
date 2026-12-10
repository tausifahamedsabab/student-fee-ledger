using Ledger.Application.Common.Exceptions;
using Ledger.Application.Common.Interfaces;
using Ledger.Application.Persistence;
using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Common;
using Ledger.Domain.Entities;

namespace Ledger.Application.Payments;

/// <summary>
/// Records payments and reversals under PostgreSQL concurrency control:
/// the student row is locked (SELECT … FOR UPDATE) before the due amount
/// is validated, the receipt counter increment and the payment insert
/// share one transaction, and idempotency keys make retries safe. Redis
/// is never involved in financial locking. Payments are never updated or
/// deleted — corrections are reversals.
///
/// Concurrency note: two *concurrent* submissions with the same
/// idempotency key race past the pre-check; the unique index arbitrates,
/// the loser transaction rolls back (no receipt number burned) and the
/// service then replays the winner's record, so both callers observe the
/// same payment/reversal.
/// </summary>
public sealed class PaymentService : IPaymentService
{
    private readonly IStudentRepository _students;
    private readonly IBranchRepository _branches;
    private readonly IPaymentRepository _payments;
    private readonly IReceiptNumberAllocator _receiptNumbers;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public PaymentService(
        IStudentRepository students,
        IBranchRepository branches,
        IPaymentRepository payments,
        IReceiptNumberAllocator receiptNumbers,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        _students = students ?? throw new ArgumentNullException(nameof(students));
        _branches = branches ?? throw new ArgumentNullException(nameof(branches));
        _payments = payments ?? throw new ArgumentNullException(nameof(payments));
        _receiptNumbers = receiptNumbers ?? throw new ArgumentNullException(nameof(receiptNumbers));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public async Task<RecordPaymentResult> RecordPaymentAsync(RecordPaymentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateRecordRequest(request);

        // Any offset is accepted and normalized to UTC; future instants are
        // rejected before the transaction (field: receivedAt).
        var receivedAtUtc = request.ReceivedAtUtc?.ToUniversalTime();
        if (receivedAtUtc.HasValue && receivedAtUtc.Value > _clock.UtcNow)
        {
            throw ValidationException.Single("receivedAt", "ReceivedAt cannot be in the future.");
        }

        try
        {
            return await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                // Idempotent replay: same key + same payload returns the original.
                var existing = await _payments.GetByIdempotencyKeyAsync(request.IdempotencyKey, ct);
                if (existing is not null)
                {
                    EnsureSamePaymentPayload(existing, request);
                    return await BuildResultAsync(existing, isNew: false, totalPaidOverride: null, ct);
                }

                // Lock the student row first: concurrent payments for the same
                // student serialize here, so the due check below cannot race.
                var student = await _students.LockByIdAsync(request.StudentId, ct)
                    ?? throw new NotFoundException("Student", request.StudentId);

                // The branch comes from the request (the cashier's branch):
                // receipt allocation and prefix use request.BranchId even
                // when the student belongs to another branch.
                var branch = await _branches.GetByIdAsync(request.BranchId, ct)
                    ?? throw new NotFoundException("Branch", request.BranchId);

                var netPaid = await _payments.GetNetPaidAmountByStudentAsync(student.Id, ct);
                var due = student.GetDueAmount(netPaid);
                if (request.Amount > due)
                {
                    throw new DomainException(
                        $"Payment amount {request.Amount} exceeds the outstanding due {due} for this student.");
                }

                var now = _clock.UtcNow;

                // Counter increment + payment insert share this transaction:
                // if the insert fails, the increment rolls back too (gapless).
                var sequence = await _receiptNumbers.AllocateNextAsync(request.BranchId, ct);
                var receiptNo = Payment.FormatReceiptNo(branch.Code, sequence);

                var payment = new Payment(
                    Guid.NewGuid(),
                    student.Id,
                    branch.Id,
                    receiptNo,
                    request.Amount,
                    receivedAtUtc ?? now,
                    request.IdempotencyKey,
                    now);

                await _payments.AddAsync(payment, ct);
                await _unitOfWork.SaveChangesAsync(ct);
                return new RecordPaymentResult(
                    payment,
                    IsNew: true,
                    student,
                    branch,
                    TotalPaid: checked(netPaid + request.Amount),
                    DueAmount: student.GetDueAmount(checked(netPaid + request.Amount)));
            }, cancellationToken);
        }
        catch (DuplicateKeyException)
        {
            // Concurrent duplicate submission: the winner committed first
            // (our transaction rolled back, burning no receipt number).
            // Replay the winner's payment when the payload matches.
            var existing = await _payments.GetByIdempotencyKeyAsync(request.IdempotencyKey, cancellationToken);
            if (existing is not null)
            {
                EnsureSamePaymentPayload(existing, request);
                return await BuildResultAsync(existing, isNew: false, totalPaidOverride: null, cancellationToken);
            }

            throw;
        }
    }

    /// <summary>
    /// Builds the collection result for an existing payment (replay paths):
    /// loads student/branch and the current net-paid total (reversed
    /// payments excluded) and derives the due from the stored payable.
    /// </summary>
    private async Task<RecordPaymentResult> BuildResultAsync(
        Payment payment,
        bool isNew,
        long? totalPaidOverride,
        CancellationToken cancellationToken)
    {
        var student = await _students.GetByIdAsync(payment.StudentId, cancellationToken)
            ?? throw new NotFoundException("Student", payment.StudentId);
        var branch = await _branches.GetByIdAsync(payment.BranchId, cancellationToken)
            ?? throw new NotFoundException("Branch", payment.BranchId);
        var totalPaid = totalPaidOverride
            ?? await _payments.GetNetPaidAmountByStudentAsync(payment.StudentId, cancellationToken);
        return new RecordPaymentResult(
            payment, isNew, student, branch, totalPaid, student.GetDueAmount(totalPaid));
    }

    public async Task<ReversePaymentResult> ReversePaymentAsync(ReversePaymentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.PaymentId == Guid.Empty)
        {
            throw ValidationException.Single("paymentId", "PaymentId is required.");
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw ValidationException.Single("reason", "Reason is required.");
        }

        if (string.IsNullOrWhiteSpace(request.IdempotencyKey))
        {
            throw ValidationException.Single("idempotencyKey", "IdempotencyKey is required.");
        }

        try
        {
            return await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var payment = await _payments.GetByIdAsync(request.PaymentId, ct)
                    ?? throw new NotFoundException("Payment", request.PaymentId);

                // Lock the student row BEFORE re-reading reversal state:
                // concurrent reversals (and payments) for this student
                // serialize here, so the checks below cannot race a winner
                // that commits in between.
                var student = await _students.LockByIdAsync(payment.StudentId, ct)
                    ?? throw new NotFoundException("Student", payment.StudentId);

                var existing = await _payments.GetReversalByIdempotencyKeyAsync(request.IdempotencyKey, ct);
                if (existing is not null)
                {
                    return await BuildReversalResultAsync(existing, isNew: false, student, request, ct);
                }

                // Fresh post-lock read (the tracked payment instance may be
                // stale): a reversal committed by a concurrent winner is
                // visible now. Same key -> replay; different key -> reject.
                var winner = await _payments.GetByPaymentIdAsync(request.PaymentId, ct);
                if (winner is not null)
                {
                    if (winner.IdempotencyKey == request.IdempotencyKey)
                    {
                        return await BuildReversalResultAsync(winner, isNew: false, student, request, ct);
                    }

                    throw new ConflictException("This payment has already been reversed.");
                }

                // Full reversal only; CreateForPayment also guards repeat reversal.
                var reversal = PaymentReversal.CreateForPayment(
                    payment,
                    request.Reason,
                    request.IdempotencyKey,
                    _clock.UtcNow);

                await _payments.AddReversalAsync(reversal, ct);
                await _unitOfWork.SaveChangesAsync(ct);

                var netPaid = await _payments.GetNetPaidAmountByStudentAsync(student.Id, ct);
                return new ReversePaymentResult(
                    reversal, IsNew: true, student.Id, netPaid, student.GetDueAmount(netPaid));
            }, cancellationToken);
        }
        catch (DuplicateKeyException)
        {
            // Concurrent reversal race: either our key won under another
            // transaction (replay it) or a different key reversed the same
            // payment first (business-rule violation, 422).
            var existing = await _payments.GetReversalByIdempotencyKeyAsync(request.IdempotencyKey, cancellationToken);
            if (existing is not null)
            {
                var existingPayment = await _payments.GetByIdAsync(existing.PaymentId, cancellationToken);
                var existingStudent = existingPayment is null
                    ? null
                    : await _students.GetByIdAsync(existingPayment.StudentId, cancellationToken);
                if (existingStudent is not null)
                {
                    return await BuildReversalResultAsync(existing, isNew: false, existingStudent, request, cancellationToken);
                }
            }

            var payment = await _payments.GetByIdAsync(request.PaymentId, cancellationToken);
            if (payment?.IsReversed == true)
            {
                throw new ConflictException("This payment has already been reversed.");
            }

            throw;
        }
    }

    public async Task<Payment> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
        {
            throw ValidationException.Single("id", "A non-empty payment id is required.");
        }

        return await _payments.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException("Payment", id);
    }

    public async Task<IReadOnlyList<Payment>> ListByStudentAsync(
        Guid studentId,
        CancellationToken cancellationToken = default)
    {
        if (studentId == Guid.Empty)
        {
            throw ValidationException.Single("studentId", "A non-empty student id is required.");
        }

        if (await _students.GetByIdAsync(studentId, cancellationToken) is null)
        {
            throw new NotFoundException("Student", studentId);
        }

        return await _payments.ListByStudentAsync(studentId, cancellationToken);
    }

    private static void ValidateRecordRequest(RecordPaymentRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (request.StudentId == Guid.Empty)
        {
            errors["studentId"] = ["StudentId is required."];
        }

        if (request.BranchId == Guid.Empty)
        {
            errors["branchId"] = ["BranchId is required."];
        }

        if (request.Amount <= 0)
        {
            errors["amount"] = ["Amount must be greater than zero."];
        }

        if (string.IsNullOrWhiteSpace(request.IdempotencyKey))
        {
            errors["idempotencyKey"] = ["IdempotencyKey is required."];
        }


        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }
    }

    /// <summary>
    /// Builds the result for an existing reversal (idempotent replay): the
    /// same key for a different payment is a conflict; the same key for the
    /// same payment returns the original reversal with the student's
    /// current money state.
    /// </summary>
    private async Task<ReversePaymentResult> BuildReversalResultAsync(
        PaymentReversal existing,
        bool isNew,
        Student student,
        ReversePaymentRequest request,
        CancellationToken cancellationToken)
    {
        if (existing.PaymentId != request.PaymentId)
        {
            throw new ConflictException("Idempotency key was already used for a different reversal.");
        }

        var netPaid = await _payments.GetNetPaidAmountByStudentAsync(student.Id, cancellationToken);
        return new ReversePaymentResult(
            existing, isNew, student.Id, netPaid, student.GetDueAmount(netPaid));
    }

    private static void EnsureSamePaymentPayload(Payment existing, RecordPaymentRequest request)
    {
        if (existing.StudentId != request.StudentId
            || existing.BranchId != request.BranchId
            || existing.Amount != request.Amount)
        {
            throw new ConflictException(
                "Idempotency key was already used with a different payment payload.");
        }
    }
}
