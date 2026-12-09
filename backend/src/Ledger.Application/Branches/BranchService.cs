using FluentValidation;
using AppValidationException = Ledger.Application.Common.Exceptions.ValidationException;
using Ledger.Application.Caching;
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
    private readonly IValidator<CreateBranchRequest> _validator;
    private readonly ICacheService _cache;

    public BranchService(
        IBranchRepository branches,
        IBranchReceiptCounterRepository counters,
        IUnitOfWork unitOfWork,
        IValidator<CreateBranchRequest> validator,
        ICacheService cache)
    {
        _branches = branches ?? throw new ArgumentNullException(nameof(branches));
        _counters = counters ?? throw new ArgumentNullException(nameof(counters));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
    }

    public async Task<Branch> CreateAsync(CreateBranchRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var validation = await _validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            throw AppValidationException.FromFailures(validation.Errors);
        }

        var branch = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var created = Branch.Create(request.Name, request.Code);
            var counter = BranchReceiptCounter.Create(created.Id);

            await _branches.AddAsync(created, ct);
            await _counters.AddAsync(counter, ct);
            await _unitOfWork.SaveChangesAsync(ct);
            return created;
        }, cancellationToken);

        // Only successful writes invalidate the cache.
        await _cache.RemoveAsync(CacheKeys.BranchesAll, cancellationToken);
        return branch;
    }

    public async Task<PagedResult<BranchDto>> ListAsync(
        int? page = null,
        int? pageSize = null,
        CancellationToken cancellationToken = default)
    {
        var paging = Pagination.Normalize(page, pageSize);

        var all = await _cache.GetAsync<List<BranchDto>>(CacheKeys.BranchesAll, cancellationToken);
        if (all is null)
        {
            var (items, _) = await _branches.ListAsync(0, int.MaxValue, cancellationToken);
            all = items.Select(BranchDto.From).ToList();
            await _cache.SetAsync(CacheKeys.BranchesAll, all, cancellationToken: cancellationToken);
        }

        var pageItems = all.Skip(paging.Skip).Take(paging.Take).ToList();
        return new PagedResult<BranchDto>(pageItems, all.Count, paging.Page, paging.PageSize);
    }

    public async Task<BranchDto> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
        {
            throw AppValidationException.Single("id", "A non-empty branch id is required.");
        }

        var branch = await _branches.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException("Branch", id);
        return BranchDto.From(branch);
    }
}
