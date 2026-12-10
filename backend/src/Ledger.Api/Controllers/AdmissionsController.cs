using Ledger.Api.Contracts;
using Ledger.Application.Admissions;
using Microsoft.AspNetCore.Mvc;

namespace Ledger.Api.Controllers;

[ApiController]
[Route("api/admissions")]
[Route("admissions")]
public sealed class AdmissionsController(IAdmissionService admissions) : ControllerBase
{
    /// <summary>Admits a student with snapshotted course fees/discounts/payables.</summary>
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
}
