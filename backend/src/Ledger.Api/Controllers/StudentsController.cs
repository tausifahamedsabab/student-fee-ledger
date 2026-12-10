using Ledger.Api.Common;
using Ledger.Api.Contracts;
using Ledger.Application.Admissions;
using Ledger.Application.Payments;
using Ledger.Application.Students;
using Microsoft.AspNetCore.Mvc;

namespace Ledger.Api.Controllers;

[ApiController]
[Route("api/students")]
[Route("students")]
public sealed class StudentsController(IStudentService students, IAdmissionService admissions, IPaymentService payments) : ControllerBase
{
    /// <summary>
    /// Admits a new student (same use case as POST /api/admissions): the
    /// server snapshots course fees/discounts/payables and returns the
    /// created student with breakdown and initial due.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<AdmissionResponse>> Create(
        [FromBody] CreateAdmissionRequest request,
        CancellationToken cancellationToken)
    {
        var result = await admissions.AdmitAsync(
            new AdmitStudentRequest(
                request.BranchId,
                request.ProgramId,
                request.Name,
                request.Mobile,
                request.CourseIds,
                request.DiscountPercent),
            cancellationToken);

        return Created(
            $"/api/students/{result.Student.Id}",
            AdmissionResponse.From(result));
    }

    /// <summary>
    /// Collects a payment for a student (student id from the route; the
    /// cashier's branch comes from the body). Same use case and response
    /// as POST /payments, which remains an alias.
    /// </summary>
    [HttpPost("{studentId:guid}/payments")]
    public async Task<ActionResult<PaymentResponse>> CreatePayment(
        Guid studentId,
        [FromBody] CreatePaymentRequest request,
        CancellationToken cancellationToken)
    {
        if (!PaymentKeyResolver.TryResolvePaymentKey(Request, request.IdempotencyKey, out var idempotencyKey, out var problem))
        {
            return BadRequest(problem);
        }

        var result = await payments.RecordPaymentAsync(
            new RecordPaymentRequest(
                studentId,
                request.BranchId,
                request.Amount,
                idempotencyKey,
                request.ReceivedAt ?? request.ReceivedAtUtc),
            cancellationToken);

        return result.IsNew
            ? Created($"/api/payments/{result.Payment.Id}", PaymentResponse.From(result))
            : Ok(PaymentResponse.From(result));
    }
    [HttpGet]
    public async Task<ActionResult<PagedResponse<StudentListItemResponse>>> List(
        [FromQuery] Guid? branchId = null,
        [FromQuery] Guid? programId = null,
        [FromQuery] string? search = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null,
        CancellationToken cancellationToken = default)
    {
        var result = await students.SearchAsync(branchId, programId, search, page, pageSize, cancellationToken);
        return Ok(PagedResponse<StudentListItemResponse>.From(result, StudentListItemResponse.From));
    }

    /// <summary>Student with snapshotted courses, net paid and calculated due.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<StudentDetailsResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var details = await students.GetDetailsAsync(id, cancellationToken);
        return Ok(StudentDetailsResponse.From(details));
    }
}
