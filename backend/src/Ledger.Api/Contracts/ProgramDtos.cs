using System.ComponentModel.DataAnnotations;

namespace Ledger.Api.Contracts;

public sealed record CreateProgramRequest(
    [Required, MaxLength(200)] string Name);

public sealed record ProgramResponse(Guid Id, string Name, DateTimeOffset CreatedAtUtc)
{
    // Fully qualified: the entity name shadows the top-level Program class in this assembly.
    public static ProgramResponse From(Ledger.Domain.Entities.Program program)
        => new(program.Id, program.Name, program.CreatedAtUtc);
}
