using System.Globalization;
using Ledger.Api.Contracts;
using Ledger.Application.Reports;
using Microsoft.AspNetCore.Mvc;

namespace Ledger.Api.Controllers;

[ApiController]
[Route("api/reports/daily-collection")]
public sealed class DailyCollectionsController(IDailyCollectionService dailyCollection) : ControllerBase
{
    /// <summary>
    /// Daily collection for a branch on an Asia/Dhaka business date
    /// (`date=YYYY-MM-DD`). The service queries the UTC range
    /// [Dhaka midnight, next Dhaka midnight).
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<DailyCollectionResponse>> Get(
        [FromQuery] Guid? branchId = null,
        [FromQuery] string? date = null,
        CancellationToken cancellationToken = default)
    {
        var errors = new Dictionary<string, string[]>();

        if (!branchId.HasValue || branchId.Value == Guid.Empty)
        {
            errors["branchId"] = ["branchId is required."];
        }

        if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dhakaDate))
        {
            errors["date"] = ["date must be a valid YYYY-MM-DD date (Asia/Dhaka business day)."];
        }

        if (errors.Count > 0)
        {
            return BadRequest(new ValidationProblemDetails(errors)
            {
                Title = "Validation failed",
                Status = StatusCodes.Status400BadRequest,
            });
        }

        var result = await dailyCollection.GetAsync(branchId!.Value, dhakaDate, cancellationToken);
        return Ok(DailyCollectionResponse.From(result));
    }
}
