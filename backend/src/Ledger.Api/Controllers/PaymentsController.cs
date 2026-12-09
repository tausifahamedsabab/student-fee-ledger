using Ledger.Api.Contracts;
using Ledger.Application.Payments;
using Microsoft.AspNetCore.Mvc;

namespace Ledger.Api.Controllers;

[ApiController]
[Route("api/payments")]
public sealed class PaymentsController(IPaymentService payments) : ControllerBase
{
    /// <summary>
    /// Records a payment. The gapless receipt number is allocated by the
    /// transactional branch counter inside the same database transaction as
    /// the insert (see PaymentService) — never by a database sequence.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<PaymentResponse>> Create(
        [FromBody] CreatePaymentRequest request,
        CancellationToken cancellationToken)
    {
        var payment = await payments.RecordPaymentAsync(
            new RecordPaymentRequest(
                request.EnrollmentId,
                request.BranchId,
                request.Amount,
                request.Method,
                request.ReceivedBy,
                request.Notes,
                request.PaidAtUtc),
            cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = payment.Id }, PaymentResponse.From(payment));
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PaymentResponse>>> ListByEnrollment(
        [FromQuery] Guid? enrollmentId = null,
        CancellationToken cancellationToken = default)
    {
        if (!enrollmentId.HasValue || enrollmentId.Value == Guid.Empty)
        {
            return BadRequest(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["enrollmentId"] = ["enrollmentId is required."] })
            {
                Title = "Validation failed",
                Status = StatusCodes.Status400BadRequest,
            });
        }

        var result = await payments.ListByEnrollmentAsync(enrollmentId.Value, cancellationToken);
        return Ok(result.Select(PaymentResponse.From).ToList());
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<PaymentResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var payment = await payments.GetAsync(id, cancellationToken);
        return Ok(PaymentResponse.From(payment));
    }

    /// <summary>
    /// Fully reverses a payment. The original payment row is never modified
    /// or deleted; the reversal is a separate immutable record.
    /// </summary>
    [HttpPost("{id:guid}/reversals")]
    public async Task<ActionResult<PaymentReversalResponse>> CreateReversal(
        Guid id,
        [FromBody] CreateReversalRequest request,
        CancellationToken cancellationToken)
    {
        var reversal = await payments.ReversePaymentAsync(
            new ReversePaymentRequest(id, request.Reason, request.ReversedBy),
            cancellationToken);
        return CreatedAtAction(
            nameof(GetById),
            new { id },
            PaymentReversalResponse.From(reversal));
    }
}
