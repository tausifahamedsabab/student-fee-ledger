namespace Ledger.Domain.Common;

/// <summary>
/// Base type for entities identified by a <see cref="Guid"/>.
/// Kept free of any EF Core / ASP.NET Core dependencies.
/// </summary>
public abstract class Entity
{
    public Guid Id { get; protected set; }

    protected Entity()
    {
    }

    protected Entity(Guid id)
    {
        Guard.RequireNotEmptyGuid(id, nameof(id));
        Id = id;
    }
}
