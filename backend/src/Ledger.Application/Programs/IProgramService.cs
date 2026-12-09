using Ledger.Application.Common.Models;
using Ledger.Domain.Entities;

namespace Ledger.Application.Programs;

public sealed record CreateProgramRequest(string Name);

public interface IProgramService
{
    Task<Program> CreateAsync(CreateProgramRequest request, CancellationToken cancellationToken = default);

    Task<PagedResult<Program>> ListAsync(
        int? page = null,
        int? pageSize = null,
        CancellationToken cancellationToken = default);

    Task<Program> GetAsync(Guid id, CancellationToken cancellationToken = default);
}
