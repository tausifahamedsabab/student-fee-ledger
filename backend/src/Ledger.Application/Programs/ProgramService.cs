using FluentValidation;
using AppValidationException = Ledger.Application.Common.Exceptions.ValidationException;
using Ledger.Application.Caching;
using Ledger.Application.Common;
using Ledger.Application.Common.Exceptions;
using Ledger.Application.Common.Interfaces;
using Ledger.Application.Common.Models;
using Ledger.Application.Persistence.Repositories;
using Ledger.Domain.Entities;

namespace Ledger.Application.Programs;

public sealed class ProgramService : IProgramService
{
    private readonly IProgramRepository _programs;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;
    private readonly IValidator<CreateProgramRequest> _validator;
    private readonly ICacheService _cache;

    public ProgramService(
        IProgramRepository programs,
        IUnitOfWork unitOfWork,
        IClock clock,
        IValidator<CreateProgramRequest> validator,
        ICacheService cache)
    {
        _programs = programs ?? throw new ArgumentNullException(nameof(programs));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
    }

    public async Task<Program> CreateAsync(CreateProgramRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var validation = await _validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            throw AppValidationException.FromFailures(validation.Errors);
        }

        var program = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var created = Program.Create(request.Name, _clock.UtcNow);
            foreach (var courseRequest in request.Courses)
            {
                var course = Course.Create(created.Id, courseRequest.Name, courseRequest.FeeAmount);
                created.Courses.Add(course);
            }

            await _programs.AddAsync(created, ct);
            await _unitOfWork.SaveChangesAsync(ct);
            return created;
        }, cancellationToken);

        await _cache.RemoveAsync(CacheKeys.ProgramsAll, cancellationToken);
        return program;
    }

    public async Task<PagedResult<ProgramDto>> ListAsync(
        int? page = null,
        int? pageSize = null,
        bool? isActive = null,
        CancellationToken cancellationToken = default)
    {
        var paging = Pagination.Normalize(page, pageSize);

        var all = await _cache.GetAsync<List<ProgramDto>>(CacheKeys.ProgramsAll, cancellationToken);
        if (all is null)
        {
            var (items, _) = await _programs.ListAsync(0, int.MaxValue, cancellationToken);
            all = items.Select(ProgramDto.From).ToList();
            await _cache.SetAsync(CacheKeys.ProgramsAll, all, cancellationToken: cancellationToken);
        }

        // Soft-archive filter applies to this list only; historical program
        // lookups by id (students, dues, snapshots) are never filtered.
        IReadOnlyList<ProgramDto> filtered = isActive is null
            ? all
            : all.Where(p => p.IsActive == isActive.Value).ToList();

        var pageItems = filtered.Skip(paging.Skip).Take(paging.Take).ToList();
        return new PagedResult<ProgramDto>(pageItems, filtered.Count, paging.Page, paging.PageSize);
    }

    public async Task<ProgramDto> SetActiveAsync(Guid id, bool isActive, CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
        {
            throw AppValidationException.Single("id", "A non-empty program id is required.");
        }

        var program = await _programs.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException("Program", id);

        program.SetActive(isActive);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        await _cache.RemoveAsync(CacheKeys.ProgramsAll, cancellationToken);
        return ProgramDto.From(program);
    }

    public async Task<ProgramDto> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
        {
            throw AppValidationException.Single("id", "A non-empty program id is required.");
        }

        var program = await _programs.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException("Program", id);
        return ProgramDto.From(program);
    }
}
