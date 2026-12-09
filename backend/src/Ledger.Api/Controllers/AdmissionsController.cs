using Ledger.Api.Contracts;
using Ledger.Application.Admissions;
using Microsoft.AspNetCore.Mvc;

namespace Ledger.Api.Controllers;

[ApiController]
[Route("api/admissions")]
public sealed class AdmissionsController(IAdmissionService admissions) : ControllerBase
{
    /// <summary>Admits a student and creates their first enrollment atomically.</summary>
    [HttpPost]
    public async Task<ActionResult<AdmissionResponse>> Create(
        [FromBody] CreateAdmissionRequest request,
        CancellationToken cancellationToken)
    {
        var result = await admissions.AdmitAsync(
            new AdmitStudentRequest(
                request.BranchId,
                request.FullName,
                request.CourseIds,
                request.DiscountPercent,
                request.StudentCode,
                request.Phone,
                request.Email,
                request.EnrolledAtUtc),
            cancellationToken);

        return Created(
            $"/api/students/{result.Student.Id}",
            AdmissionResponse.From(result));
    }
}
