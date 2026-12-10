using Ledger.Api.Contracts;
using Ledger.Application.Courses;
using Microsoft.AspNetCore.Mvc;
using CreateCourseAppRequest = Ledger.Application.Courses.CreateCourseRequest;
using CreateCourseHttpRequest = Ledger.Api.Contracts.CreateCourseRequest;
using UpdateCourseFeeHttpRequest = Ledger.Api.Contracts.UpdateCourseFeeRequest;

namespace Ledger.Api.Controllers;

[ApiController]
[Route("api/courses")]
[Route("courses")]
public sealed class CoursesController(ICourseService courses) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<CourseResponse>> Create(
        [FromBody] CreateCourseHttpRequest request,
        CancellationToken cancellationToken)
    {
        var course = await courses.CreateAsync(
            new CreateCourseAppRequest(request.ProgramId, request.Name, request.FeeAmount),
            cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = course.Id }, CourseResponse.From(course));
    }

    [HttpGet]
    public async Task<ActionResult<PagedResponse<CourseResponse>>> List(
        [FromQuery] Guid? programId = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null,
        CancellationToken cancellationToken = default)
    {
        var result = await courses.ListAsync(programId, page, pageSize, cancellationToken);
        return Ok(PagedResponse<CourseResponse>.From(result, CourseResponse.From));
    }

    /// <summary>
    /// Updates only the course's current fee. Existing student_courses
    /// admission snapshots are never modified.
    /// </summary>
    [HttpPatch("{id:guid}")]
    public async Task<ActionResult<CourseResponse>> UpdateFee(
        Guid id,
        [FromBody] UpdateCourseFeeHttpRequest request,
        CancellationToken cancellationToken)
    {
        var course = await courses.UpdateFeeAsync(
            id,
            new Ledger.Application.Courses.UpdateCourseFeeRequest(request.Fee),
            cancellationToken);
        return Ok(CourseResponse.From(course));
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
