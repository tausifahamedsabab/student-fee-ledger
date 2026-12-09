namespace Ledger.Domain.Common;

/// <summary>
/// Thrown when a domain rule (depending on aggregate state) is violated.
/// Invalid arguments use <see cref="ArgumentException"/> instead; the API
/// layer will later translate both into RFC 7807 ProblemDetails.
/// </summary>
public sealed class DomainException : Exception
{
    public DomainException(string message)
        : base(message)
    {
    }

    public DomainException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
