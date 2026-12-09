using Ledger.Application.Common.Exceptions;
using Ledger.Application.Common.Interfaces;
using Ledger.Application.Persistence;
using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Common;
using Ledger.Domain.Entities;
using Ledger.Domain.Enums;

namespace Ledger.Application.Payments;

/// <summary>
/// Records payments and reversals. A payment is inserted in the same
/// database transaction that allocates its gapless receipt number, so a
/// failure anywhere rolls both back. Payments are never updated or
/// deleted — corrections are reversals.
/// </summary>
public sealed class PaymentService : IPaymentService
{
    private readonly IEnrollmentRepository _enrollments;
    private readonly IPaymentRepository _payments;
    private readonly IReceiptNumberAllocator _receiptNumbers;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public PaymentService(
        IEnrollmentRepository enrollments,
        IPaymentRepository payments,
        IReceiptNumberAllocator receiptNumbers,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        _enrollments = enrollments ?? throw new ArgumentNullException(nameof(enrollments));
        _payments = payments ?? throw new ArgumentNullException(nameof(payments));
        _receiptNumbers = receiptNumbers ?? throw new ArgumentNullException(nameof(receiptNumbers));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public Task<Payment> RecordPaymentAsync(RecordPaymentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Validate cheap invariants before opening a transaction or
        // touching the receipt counter.
        if (request.EnrollmentId == Guid.Empty)
        {
            throw new ArgumentException("EnrollmentId is required.", nameof(request));
        }

        if (request.BranchId == Guid.Empty)
        {
            throw new ArgumentException("BranchId is required.", nameof(request));
        }

        if (request.Amount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(request.Amount), request.Amount, "Amount must be greater than zero.");
        }

        if (!Enum.IsDefined(request.Method))
        {
            throw new ArgumentOutOfRangeException(nameof(request.Method), request.Method, "Unknown payment method.");
        }

        if (string.IsNullOrWhiteSpace(request.ReceivedBy))
        {
            throw new ArgumentException("ReceivedBy is required.", nameof(request));
        }

        if (request.PaidAtUtc.HasValue && request.PaidAtUtc.Value.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("PaidAtUtc must be in UTC (offset zero).", nameof(request));
        }

        return _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var enrollment = await _enrollments.GetByIdAsync(request.EnrollmentId, ct)
                ?? throw new NotFoundException("Enrollment", request.EnrollmentId);

            if (enrollment.BranchId != request.BranchId)
            {
                throw new DomainException("The enrollment does not belong to the specified branch.");
            }

            if (enrollment.Status != EnrollmentStatus.Active)
            {
                throw new DomainException("Payments cannot be recorded against a cancelled enrollment.");
            }

            var paidAtUtc = request.PaidAtUtc ?? _clock.UtcNow;
            var now = _clock.UtcNow;

            // Counter increment + payment insert share this transaction:
            // if the insert (or SaveChanges) fails, the increment rolls
            // back too and the receipt numbering stays gapless.
            var receiptNumber = await _receiptNumbers.AllocateNextAsync(request.BranchId, ct);

            var payment = new Payment(
                Guid.NewGuid(),
                request.BranchId,
                request.EnrollmentId,
                receiptNumber,
                request.Amount,
                request.Method,
                paidAtUtc,
                request.ReceivedBy,
                request.Notes,
                now);

            await _payments.AddAsync(payment, ct);
            await _unitOfWork.SaveChangesAsync(ct);
            return payment;
        }, cancellationToken);
    }

    public Task<PaymentReversal> ReversePaymentAsync(ReversePaymentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.PaymentId == Guid.Empty)
        {
            throw new ArgumentException("PaymentId is required.", nameof(request));
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new ArgumentException("Reason is required.", nameof(request));
        }

        if (string.IsNullOrWhiteSpace(request.ReversedBy))
        {
            throw new ArgumentException("ReversedBy is required.", nameof(request));
        }

        return _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var payment = await _payments.GetByIdAsync(request.PaymentId, ct)
                ?? throw new NotFoundException("Payment", request.PaymentId);

            // Full reversal only; CreateForPayment also guards against repeat reversal.
            var reversal = PaymentReversal.CreateForPayment(
                payment,
                request.Reason,
                request.ReversedBy,
                _clock.UtcNow);

            await _payments.AddReversalAsync(reversal, ct);
            await _unitOfWork.SaveChangesAsync(ct);
            return reversal;
        }, cancellationToken);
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

    public async Task<IReadOnlyList<Payment>> ListByEnrollmentAsync(
        Guid enrollmentId,
        CancellationToken cancellationToken = default)
    {
        if (enrollmentId == Guid.Empty)
        {
            throw ValidationException.Single("enrollmentId", "A non-empty enrollment id is required.");
        }

        if (await _enrollments.GetByIdAsync(enrollmentId, cancellationToken) is null)
        {
            throw new NotFoundException("Enrollment", enrollmentId);
        }

        return await _payments.ListByEnrollmentAsync(enrollmentId, cancellationToken);
    }
}
