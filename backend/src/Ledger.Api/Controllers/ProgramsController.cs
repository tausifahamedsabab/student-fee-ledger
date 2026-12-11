using Ledger.Api.Contracts;
using Ledger.Application.Programs;
using Microsoft.AspNetCore.Mvc;
using CreateProgramAppRequest = Ledger.Application.Programs.CreateProgramRequest;
using CreateProgramCourseAppRequest = Ledger.Application.Programs.CreateProgramCourseRequest;
using CreateProgramHttpRequest = Ledger.Api.Contracts.CreateProgramRequest;

namespace Ledger.Api.Controllers;

[ApiController]
[Route("api/programs")]
[Route("programs")]
public sealed class ProgramsController(IProgramService programs) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<ProgramResponse>> Create(
        [FromBody] CreateProgramHttpRequest request,
        CancellationToken cancellationToken)
    {
        var program = await programs.CreateAsync(
            new CreateProgramAppRequest(
                request.Name,
                request.Courses.Select(c => new CreateProgramCourseAppRequest(c.Name, c.Fee)).ToList()),
            cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = program.Id }, ProgramResponse.From(program));
    }

    [HttpGet]
    public async Task<ActionResult<PagedResponse<ProgramResponse>>> List(
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null,
        [FromQuery] bool? isActive = null,
        CancellationToken cancellationToken = default)
    {
        var result = await programs.ListAsync(page, pageSize, isActive, cancellationToken);
        return Ok(PagedResponse<ProgramResponse>.From(result, ProgramResponse.From));
    }

    /// <summary>
    /// Soft-archives (isActive=false) or restores (isActive=true) a program.
    /// The program, its courses, and all historical records are preserved;
    /// archived programs are only excluded from active lists and admissions.
    /// </summary>
    [HttpPatch("{id:guid}")]
    public async Task<ActionResult<ProgramResponse>> SetActive(
        Guid id,
        [FromBody] UpdateProgramStatusRequest request,
        CancellationToken cancellationToken)
    {
        var program = await programs.SetActiveAsync(id, request.IsActive, cancellationToken);
        return Ok(ProgramResponse.From(program));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ProgramResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var program = await programs.GetAsync(id, cancellationToken);
        return Ok(ProgramResponse.From(program));
    }
}
