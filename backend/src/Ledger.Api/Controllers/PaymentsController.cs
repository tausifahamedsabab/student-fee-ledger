using Ledger.Api.Contracts;
using Ledger.Application.Payments;
using Microsoft.AspNetCore.Mvc;

namespace Ledger.Api.Controllers;

[ApiController]
[Route("api/payments")]
[Route("payments")]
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
        var headerKey = Request.Headers["Idempotency-Key"].FirstOrDefault();
        var suppliedKey = !string.IsNullOrWhiteSpace(headerKey)
            ? headerKey.Trim()
            : request.IdempotencyKey?.Trim();
        if (suppliedKey is { Length: > 100 })
        {
            return BadRequest(new ValidationProblemDetails(
                new Dictionary<string, string[]>
                {
                    ["idempotencyKey"] = ["Idempotency-Key must be at most 100 characters."],
                })
            {
                Title = "Validation failed",
                Status = StatusCodes.Status400BadRequest,
            });
        }

        // No key supplied either way: generate a fresh server-side key so
        // this is a normal (non-replayable) payment creation. A supplied
        // key (header preferred, body fallback) keeps replay semantics.
        var idempotencyKey = !string.IsNullOrWhiteSpace(suppliedKey)
            ? suppliedKey
            : Guid.NewGuid().ToString();

        var result = await payments.RecordPaymentAsync(
            new RecordPaymentRequest(
                request.StudentId,
                request.BranchId,
                request.Amount,
                idempotencyKey,
                request.ReceivedAtUtc),
            cancellationToken);

        return result.IsNew
            ? CreatedAtAction(nameof(GetById), new { id = result.Payment.Id }, PaymentResponse.From(result))
            : Ok(PaymentResponse.From(result));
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
    /// Canonical route is the singular form; the plural route is kept as a
    /// backward-compatible alias. The idempotency key comes from the
    /// `Idempotency-Key` header (preferred, must be a UUID) or, for older
    /// clients, the body's `idempotencyKey` field.
    /// </summary>
    [HttpPost("{id:guid}/reversal")]
    [HttpPost("{id:guid}/reversals")]
    public async Task<ActionResult<PaymentReversalResponse>> CreateReversal(
        Guid id,
        [FromBody] CreateReversalRequest request,
        CancellationToken cancellationToken)
    {
        var headerKey = Request.Headers["Idempotency-Key"].FirstOrDefault();
        var suppliedKey = !string.IsNullOrWhiteSpace(headerKey)
            ? headerKey.Trim()
            : request.IdempotencyKey?.Trim();

        string idempotencyKey;
        if (string.IsNullOrWhiteSpace(suppliedKey))
        {
            // No key supplied: server-generated key for this attempt only.
            // The one-reversal-per-payment rule still applies (unique index
            // + post-lock checks); a repeat attempt gets a fresh key and is
            // rejected as already-reversed rather than replayed.
            idempotencyKey = Guid.NewGuid().ToString();
        }
        else if (!Guid.TryParse(suppliedKey, out _))
        {
            return BadRequest(new ValidationProblemDetails(
                new Dictionary<string, string[]>
                {
                    ["idempotencyKey"] = ["Idempotency-Key header (or idempotencyKey body field) must be a valid UUID."],
                })
            {
                Title = "Validation failed",
                Status = StatusCodes.Status400BadRequest,
            });
        }
        else
        {
            idempotencyKey = suppliedKey;
        }

        var result = await payments.ReversePaymentAsync(
            new ReversePaymentRequest(id, request.Reason, idempotencyKey),
            cancellationToken);

        return result.IsNew
            ? CreatedAtAction(nameof(GetById), new { id }, PaymentReversalResponse.From(result))
            : Ok(PaymentReversalResponse.From(result));
    }
}
