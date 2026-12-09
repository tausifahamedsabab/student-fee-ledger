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

    public ProgramService(IProgramRepository programs, IUnitOfWork unitOfWork, IClock clock)
    {
        _programs = programs ?? throw new ArgumentNullException(nameof(programs));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public async Task<Program> CreateAsync(CreateProgramRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var program = Program.Create(request.Name, _clock.UtcNow);
        await _programs.AddAsync(program, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return program;
    }

    public async Task<PagedResult<Program>> ListAsync(
        int? page = null,
        int? pageSize = null,
        CancellationToken cancellationToken = default)
    {
        var paging = Pagination.Normalize(page, pageSize);
        var (items, totalCount) = await _programs.ListAsync(paging.Skip, paging.Take, cancellationToken);
        return new PagedResult<Program>(items, totalCount, paging.Page, paging.PageSize);
    }

    public async Task<Program> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
        {
            throw ValidationException.Single("id", "A non-empty program id is required.");
        }

        return await _programs.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException("Program", id);
    }
}
