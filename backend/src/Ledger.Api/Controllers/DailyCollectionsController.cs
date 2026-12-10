using Ledger.Api.Common;
using Ledger.Api.Contracts;
using Ledger.Application.Reports;
using Microsoft.AspNetCore.Mvc;

namespace Ledger.Api.Controllers;

/// <summary>
/// Legacy alias for the daily collection report; the canonical route is
/// `GET /api/branches/{branchId}/collections` (see BranchesController).
/// Both call the same service and return identical data.
/// </summary>
[ApiController]
[Route("api/reports/daily-collection")]
[Route("reports/daily-collection")]
public sealed class DailyCollectionsController(IDailyCollectionService dailyCollection) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<DailyCollectionResponse>> Get(
        [FromQuery] Guid? branchId = null,
        [FromQuery] string? date = null,
        CancellationToken cancellationToken = default)
    {
        if (DailyCollectionRequest.Validate(branchId, date, out var branchIdValue, out var dhakaDate) is { } problem)
        {
            return BadRequest(problem);
        }

        var result = await dailyCollection.GetAsync(branchIdValue, dhakaDate, cancellationToken);
        return Ok(DailyCollectionResponse.From(result));
    }
}
