using Ledger.Api.Contracts;
using Ledger.Application.Enrollments;
using Ledger.Domain.Enums;
using Microsoft.AspNetCore.Mvc;
using CreateEnrollmentAppRequest = Ledger.Application.Enrollments.CreateEnrollmentRequest;
using CreateEnrollmentHttpRequest = Ledger.Api.Contracts.CreateEnrollmentRequest;

namespace Ledger.Api.Controllers;

[ApiController]
[Route("api/enrollments")]
public sealed class EnrollmentsController(IEnrollmentService enrollments) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<EnrollmentResponse>> Create(
        [FromBody] CreateEnrollmentHttpRequest request,
        CancellationToken cancellationToken)
    {
        var enrollment = await enrollments.CreateAsync(
            new CreateEnrollmentAppRequest(
                request.StudentId,
                request.BranchId,
                request.CourseIds,
                request.DiscountPercent,
                request.EnrolledAtUtc),
            cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = enrollment.Id }, EnrollmentResponse.From(enrollment));
    }

    [HttpGet]
    public async Task<ActionResult<PagedResponse<EnrollmentResponse>>> List(
        [FromQuery] Guid? studentId = null,
        [FromQuery] Guid? branchId = null,
        [FromQuery] EnrollmentStatus? status = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null,
        CancellationToken cancellationToken = default)
    {
        var result = await enrollments.ListAsync(studentId, branchId, status, page, pageSize, cancellationToken);
        return Ok(PagedResponse<EnrollmentResponse>.From(result, e => EnrollmentResponse.From(e)));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<EnrollmentResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var enrollment = await enrollments.GetAsync(id, cancellationToken);
        return Ok(EnrollmentResponse.From(enrollment));
    }

    [HttpPost("{id:guid}/courses")]
    public async Task<ActionResult<EnrollmentCourseResponse>> AddCourse(
        Guid id,
        [FromBody] AddCourseRequest request,
        CancellationToken cancellationToken)
    {
        var enrollmentCourse = await enrollments.AddCourseAsync(id, request.CourseId, cancellationToken);
        return CreatedAtAction(
            nameof(GetById),
            new { id },
            EnrollmentCourseResponse.From(enrollmentCourse));
    }

    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult<EnrollmentResponse>> Cancel(
        Guid id,
        CancellationToken cancellationToken)
    {
        var enrollment = await enrollments.CancelAsync(id, cancellationToken);
        return Ok(EnrollmentResponse.From(enrollment));
    }
}
