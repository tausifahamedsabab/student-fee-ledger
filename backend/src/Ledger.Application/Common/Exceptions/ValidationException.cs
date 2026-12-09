namespace Ledger.Application.Common.Exceptions;

/// <summary>
/// Field-level validation failures detected by an application service.
/// The API layer maps it to RFC 7807 ProblemDetails with status 400 and
/// the <see cref="Errors"/> dictionary as the `errors` extension.
/// </summary>
public sealed class ValidationException : Exception
{
    public ValidationException(IReadOnlyDictionary<string, string[]> errors)
        : base("One or more validation errors occurred.")
    {
        Errors = errors;
    }

    public IReadOnlyDictionary<string, string[]> Errors { get; }

    public static ValidationException Single(string field, string message)
        => new(new Dictionary<string, string[]> { [field] = [message] });
}
