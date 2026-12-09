namespace Ledger.Application.Common.Exceptions;

/// <summary>
/// Thrown when a referenced resource does not exist. The API layer maps it
/// to RFC 7807 ProblemDetails with status 404.
/// </summary>
public sealed class NotFoundException : Exception
{
    public NotFoundException(string resourceName, Guid id)
        : base($"{resourceName} '{id}' was not found.")
    {
        ResourceName = resourceName;
        ResourceId = id;
    }

    public NotFoundException(string message)
        : base(message)
    {
    }

    public string? ResourceName { get; }

    public Guid? ResourceId { get; }
}
