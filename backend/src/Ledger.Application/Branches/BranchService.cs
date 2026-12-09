using Ledger.Application.Common;
using Ledger.Application.Common.Exceptions;
using Ledger.Application.Common.Interfaces;
using Ledger.Application.Common.Models;
using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Entities;

namespace Ledger.Application.Branches;

public sealed class BranchService : IBranchService
{
    private readonly IBranchRepository _branches;
    private readonly IBranchReceiptCounterRepository _counters;
    private readonly IUnitOfWork _unitOfWork;

    public BranchService(
        IBranchRepository branches,
        IBranchReceiptCounterRepository counters,
        IUnitOfWork unitOfWork)
    {
        _branches = branches ?? throw new ArgumentNullException(nameof(branches));
        _counters = counters ?? throw new ArgumentNullException(nameof(counters));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public Task<Branch> CreateAsync(CreateBranchRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var branch = Branch.Create(request.Name, request.Code);
            var counter = BranchReceiptCounter.Create(branch.Id);

            await _branches.AddAsync(branch, ct);
            await _counters.AddAsync(counter, ct);
            await _unitOfWork.SaveChangesAsync(ct);
            return branch;
        }, cancellationToken);
    }

    public async Task<PagedResult<Branch>> ListAsync(
        int? page = null,
        int? pageSize = null,
        CancellationToken cancellationToken = default)
    {
        var paging = Pagination.Normalize(page, pageSize);
        var (items, totalCount) = await _branches.ListAsync(paging.Skip, paging.Take, cancellationToken);
        return new PagedResult<Branch>(items, totalCount, paging.Page, paging.PageSize);
    }

    public async Task<Branch> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
        {
            throw ValidationException.Single("id", "A non-empty branch id is required.");
        }

        return await _branches.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException("Branch", id);
    }
}
