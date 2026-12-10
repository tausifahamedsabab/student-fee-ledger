using Ledger.Api.Contracts;
using Ledger.Application.Admissions;
using Ledger.Application.Students;
using Microsoft.AspNetCore.Mvc;

namespace Ledger.Api.Controllers;

[ApiController]
[Route("api/students")]
[Route("students")]
public sealed class StudentsController(IStudentService students, IAdmissionService admissions) : ControllerBase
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
