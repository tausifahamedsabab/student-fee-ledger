using Ledger.Api.Contracts;
using Ledger.Application.Courses;
using Microsoft.AspNetCore.Mvc;
using CreateCourseAppRequest = Ledger.Application.Courses.CreateCourseRequest;
using CreateCourseHttpRequest = Ledger.Api.Contracts.CreateCourseRequest;

namespace Ledger.Api.Controllers;

[ApiController]
[Route("api/courses")]
public sealed class CoursesController(ICourseService courses) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<CourseResponse>> Create(
        [FromBody] CreateCourseHttpRequest request,
        CancellationToken cancellationToken)
    {
        var course = await courses.CreateAsync(
            new CreateCourseAppRequest(
                request.BranchId,
                request.Name,
                request.Code,
                request.FeeAmount,
                request.Description,
                request.DurationMonths),
            cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = course.Id }, CourseResponse.From(course));
    }

    [HttpGet]
    public async Task<ActionResult<PagedResponse<CourseResponse>>> List(
        [FromQuery] Guid? branchId = null,
        [FromQuery] bool? activeOnly = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null,
        CancellationToken cancellationToken = default)
    {
        var result = await courses.ListAsync(branchId, activeOnly, page, pageSize, cancellationToken);
        return Ok(PagedResponse<CourseResponse>.From(result, CourseResponse.From));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<CourseResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var course = await courses.GetAsync(id, cancellationToken);
        return Ok(CourseResponse.From(course));
    }
}
