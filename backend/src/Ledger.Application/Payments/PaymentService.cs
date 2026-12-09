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

        try
        {
            return await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                // Idempotent replay: same key + same payload returns the original.
                var existing = await _payments.GetByIdempotencyKeyAsync(request.IdempotencyKey, ct);
                if (existing is not null)
                {
                    EnsureSamePaymentPayload(existing, request);
                    return new RecordPaymentResult(existing, IsNew: false);
                }

                // Lock the student row first: concurrent payments for the same
                // student serialize here, so the due check below cannot race.
                var student = await _students.LockByIdAsync(request.StudentId, ct)
                    ?? throw new NotFoundException("Student", request.StudentId);

                if (student.BranchId != request.BranchId)
                {
                    throw new DomainException("The student does not belong to the specified branch.");
                }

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
                    request.ReceivedAtUtc ?? now,
                    request.IdempotencyKey,
                    now);

                await _payments.AddAsync(payment, ct);
                await _unitOfWork.SaveChangesAsync(ct);
                return new RecordPaymentResult(payment, IsNew: true);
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
                return new RecordPaymentResult(existing, IsNew: false);
            }

            throw;
        }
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
                var existing = await _payments.GetReversalByIdempotencyKeyAsync(request.IdempotencyKey, ct);
                if (existing is not null)
                {
                    if (existing.PaymentId != request.PaymentId)
                    {
                        throw new ConflictException("Idempotency key was already used for a different reversal.");
                    }

                    return new ReversePaymentResult(existing, IsNew: false);
                }

                var payment = await _payments.GetByIdAsync(request.PaymentId, ct)
                    ?? throw new NotFoundException("Payment", request.PaymentId);

                // Full reversal only; CreateForPayment also guards repeat reversal.
                var reversal = PaymentReversal.CreateForPayment(
                    payment,
                    request.Reason,
                    request.IdempotencyKey,
                    _clock.UtcNow);

                await _payments.AddReversalAsync(reversal, ct);
                await _unitOfWork.SaveChangesAsync(ct);
                return new ReversePaymentResult(reversal, IsNew: true);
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
                if (existing.PaymentId != request.PaymentId)
                {
                    throw new ConflictException("Idempotency key was already used for a different reversal.");
                }

                return new ReversePaymentResult(existing, IsNew: false);
            }

            var payment = await _payments.GetByIdAsync(request.PaymentId, cancellationToken);
            if (payment?.IsReversed == true)
            {
                throw new BusinessRuleException("This payment has already been reversed.");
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

        if (request.ReceivedAtUtc.HasValue && request.ReceivedAtUtc.Value.Offset != TimeSpan.Zero)
        {
            errors["receivedAtUtc"] = ["ReceivedAtUtc must be in UTC (offset zero)."];
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }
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
