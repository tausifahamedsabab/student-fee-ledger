using FluentValidation.Results;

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

    /// <summary>
    /// Builds a ValidationException from FluentValidation failures, grouping
    /// messages by field with the first character lower-cased to match the
    /// frontend's camelCase form fields (e.g. "Code" → "code",
    /// "Courses[0].FeeAmount" → "courses[0].FeeAmount").
    /// </summary>
    public static ValidationException FromFailures(IEnumerable<ValidationFailure> failures)
    {
        var errors = new Dictionary<string, List<string>>();
        foreach (var failure in failures)
        {
            var key = string.IsNullOrEmpty(failure.PropertyName)
                ? failure.PropertyName
                : char.ToLowerInvariant(failure.PropertyName[0]) + failure.PropertyName[1..];
            if (!errors.TryGetValue(key, out var messages))
            {
                messages = [];
                errors[key] = messages;
            }

            messages.Add(failure.ErrorMessage);
        }

        return new ValidationException(errors.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray()));
    }
}
