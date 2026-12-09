namespace Ledger.Application.Common.Exceptions;

/// <summary>
/// Thrown when a request conflicts with current state in a way that is not
/// a plain validation failure — e.g. an idempotency key replayed with a
/// different payload. The API layer maps it to 409 ProblemDetails.
/// </summary>
public sealed class ConflictException : Exception
{
    public ConflictException(string message)
        : base(message)
    {
    }
}
