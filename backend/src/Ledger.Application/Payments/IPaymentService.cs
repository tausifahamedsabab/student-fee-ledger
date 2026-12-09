using Ledger.Domain.Entities;
using Ledger.Domain.Enums;

namespace Ledger.Application.Payments;

public sealed record RecordPaymentRequest(
    Guid EnrollmentId,
    Guid BranchId,
    long Amount,
    PaymentMethod Method,
    string ReceivedBy,
    string? Notes = null,
    DateTimeOffset? PaidAtUtc = null);

public sealed record ReversePaymentRequest(
    Guid PaymentId,
    string Reason,
    string ReversedBy);

public interface IPaymentService
{
    Task<Payment> RecordPaymentAsync(RecordPaymentRequest request, CancellationToken cancellationToken = default);

    Task<PaymentReversal> ReversePaymentAsync(ReversePaymentRequest request, CancellationToken cancellationToken = default);

    /// <returns>The payment including its reversal (if any).</returns>
    Task<Payment> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <returns>Payments of an enrollment (including reversals), newest first.</returns>
    Task<IReadOnlyList<Payment>> ListByEnrollmentAsync(Guid enrollmentId, CancellationToken cancellationToken = default);
}
