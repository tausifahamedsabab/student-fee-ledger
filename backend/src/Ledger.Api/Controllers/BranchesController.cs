using Ledger.Api.Common;
using Ledger.Api.Contracts;
using Ledger.Application.Branches;
using Ledger.Application.Reports;
using Microsoft.AspNetCore.Mvc;
using CreateBranchAppRequest = Ledger.Application.Branches.CreateBranchRequest;
using CreateBranchHttpRequest = Ledger.Api.Contracts.CreateBranchRequest;

namespace Ledger.Api.Controllers;

[ApiController]
[Route("api/branches")]
[Route("branches")]
public sealed class BranchesController(
    IBranchService branches,
    IDailyCollectionService dailyCollection,
    IBranchDueReportService branchDues) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<BranchResponse>> Create(
        [FromBody] CreateBranchHttpRequest request,
        CancellationToken cancellationToken)
    {
        var branch = await branches.CreateAsync(
            new CreateBranchAppRequest(request.Name, request.Code),
            cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = branch.Id }, BranchResponse.From(branch));
    }

    [HttpGet]
    public async Task<ActionResult<PagedResponse<BranchResponse>>> List(
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null,
        CancellationToken cancellationToken = default)
    {
        var result = await branches.ListAsync(page, pageSize, cancellationToken);
        return Ok(PagedResponse<BranchResponse>.From(result, BranchResponse.From));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<BranchResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var branch = await branches.GetAsync(id, cancellationToken);
        return Ok(BranchResponse.From(branch));
    }

    /// <summary>
    /// Canonical daily collection report for a branch on an Asia/Dhaka
    /// business date (`?date=YYYY-MM-DD`). Identical data to the legacy
    /// `GET /api/reports/daily-collection?branchId=…` alias.
    /// </summary>
    [HttpGet("{branchId:guid}/collections")]
    public async Task<ActionResult<DailyCollectionResponse>> GetDailyCollection(
        Guid branchId,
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

    /// <summary>
    /// Outstanding dues for a branch, aggregated by program. Student
    /// counts include only students with a positive outstanding due;
    /// unknown branches return 404.
    /// </summary>
    [HttpGet("{branchId:guid}/dues")]
    public async Task<ActionResult<BranchDueReportResponse>> GetDues(
        Guid branchId,
        CancellationToken cancellationToken)
    {
        var result = await branchDues.GetAsync(branchId, cancellationToken);
        return Ok(BranchDueReportResponse.From(result));
    }
}
