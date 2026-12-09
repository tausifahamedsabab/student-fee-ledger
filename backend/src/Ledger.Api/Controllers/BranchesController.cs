using Ledger.Api.Contracts;
using Ledger.Application.Branches;
using Microsoft.AspNetCore.Mvc;
using CreateBranchAppRequest = Ledger.Application.Branches.CreateBranchRequest;
using CreateBranchHttpRequest = Ledger.Api.Contracts.CreateBranchRequest;

namespace Ledger.Api.Controllers;

[ApiController]
[Route("api/branches")]
public sealed class BranchesController(IBranchService branches) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<BranchResponse>> Create(
        [FromBody] CreateBranchHttpRequest request,
        CancellationToken cancellationToken)
    {
        var branch = await branches.CreateAsync(
            new CreateBranchAppRequest(request.Name, request.Code, request.Address),
            cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = branch.Id }, BranchResponse.From(branch));
    }

    [HttpGet]
    public async Task<ActionResult<PagedResponse<BranchResponse>>> List(
        [FromQuery] bool activeOnly = false,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null,
        CancellationToken cancellationToken = default)
    {
        var result = await branches.ListAsync(activeOnly, page, pageSize, cancellationToken);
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
}
