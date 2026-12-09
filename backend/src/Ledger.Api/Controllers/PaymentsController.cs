using Ledger.Api.Contracts;
using Ledger.Application.Payments;
using Microsoft.AspNetCore.Mvc;

namespace Ledger.Api.Controllers;

[ApiController]
[Route("api/payments")]
public sealed class PaymentsController(IPaymentService payments) : ControllerBase
{
    /// <summary>
    /// Records a payment. The gapless receipt number is allocated from the
    /// branch counter inside the same transaction as the insert; the amount
    /// is validated against the calculated due under a student-row lock.
    /// Replaying the same idempotency key returns the original payment (200).
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<PaymentResponse>> Create(
        [FromBody] CreatePaymentRequest request,
        CancellationToken cancellationToken)
    {
        var result = await payments.RecordPaymentAsync(
            new RecordPaymentRequest(
                request.StudentId,
                request.BranchId,
                request.Amount,
                request.IdempotencyKey,
                request.ReceivedAtUtc),
            cancellationToken);

        return result.IsNew
            ? CreatedAtAction(nameof(GetById), new { id = result.Payment.Id }, PaymentResponse.From(result.Payment))
            : Ok(PaymentResponse.From(result.Payment));
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PaymentResponse>>> ListByStudent(
        [FromQuery] Guid? studentId = null,
        CancellationToken cancellationToken = default)
    {
        if (!studentId.HasValue || studentId.Value == Guid.Empty)
        {
            return BadRequest(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["studentId"] = ["studentId is required."] })
            {
                Title = "Validation failed",
                Status = StatusCodes.Status400BadRequest,
            });
        }

        var result = await payments.ListByStudentAsync(studentId.Value, cancellationToken);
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
    /// Fully reverses a payment (idempotent by key; replay returns the
    /// original reversal with 200). The original row is never modified.
    /// </summary>
    [HttpPost("{id:guid}/reversals")]
    public async Task<ActionResult<PaymentReversalResponse>> CreateReversal(
        Guid id,
        [FromBody] CreateReversalRequest request,
        CancellationToken cancellationToken)
    {
        var result = await payments.ReversePaymentAsync(
            new ReversePaymentRequest(id, request.Reason, request.IdempotencyKey),
            cancellationToken);

        return result.IsNew
            ? CreatedAtAction(nameof(GetById), new { id }, PaymentReversalResponse.From(result.Reversal))
            : Ok(PaymentReversalResponse.From(result.Reversal));
    }
}
