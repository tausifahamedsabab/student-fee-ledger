using Ledger.Api.Contracts;
using Ledger.Application.Students;
using Microsoft.AspNetCore.Mvc;

namespace Ledger.Api.Controllers;

[ApiController]
[Route("api/students")]
public sealed class StudentsController(IStudentService students) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResponse<StudentResponse>>> List(
        [FromQuery] Guid? branchId = null,
        [FromQuery] Guid? programId = null,
        [FromQuery] string? search = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null,
        CancellationToken cancellationToken = default)
    {
        var result = await students.SearchAsync(branchId, programId, search, page, pageSize, cancellationToken);
        return Ok(PagedResponse<StudentResponse>.From(result, StudentResponse.From));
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
