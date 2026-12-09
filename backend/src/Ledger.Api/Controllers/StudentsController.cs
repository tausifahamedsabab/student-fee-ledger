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
        [FromQuery] string? search = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null,
        CancellationToken cancellationToken = default)
    {
        var result = await students.SearchAsync(branchId, search, page, pageSize, cancellationToken);
        return Ok(PagedResponse<StudentResponse>.From(result, StudentResponse.From));
    }

    /// <summary>Student with enrollments, snapshotted courses and per-enrollment balances.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<StudentDetailsResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var details = await students.GetDetailsAsync(id, cancellationToken);
        return Ok(StudentDetailsResponse.From(details));
    }
}
