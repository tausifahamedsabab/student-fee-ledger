namespace Ledger.Domain.Common;

internal static class Guard
{
    public static Guid RequireNotEmptyGuid(Guid value, string paramName)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException("A non-empty Guid is required.", paramName);
        }

        return value;
    }

    public static string RequireRequiredString(string? value, string paramName, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("A non-empty value is required.", paramName);
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ArgumentException($"Value must not exceed {maxLength} characters.", paramName);
        }

        return trimmed;
    }

    public static string? OptionalString(string? value, string paramName, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ArgumentException($"Value must not exceed {maxLength} characters.", paramName);
        }

        return trimmed;
    }

    /// <summary>Requires a string that, after trimming, is exactly <paramref name="length"/> characters.</summary>
    public static string RequireFixedLengthString(string? value, string paramName, int length)
    {
        var result = RequireRequiredString(value, paramName, length);
        if (result.Length != length)
        {
            throw new ArgumentException($"Value must be exactly {length} characters.", paramName);
        }

        return result;
    }

    /// <summary>
    /// All timestamps are stored as timestamptz in UTC. Callers must supply
    /// a <see cref="DateTimeOffset"/> whose offset is exactly zero; silently
    /// converting a local (e.g. Asia/Dhaka +06:00) value could hide bugs.
    /// </summary>
    public static DateTimeOffset RequireUtc(DateTimeOffset value, string paramName)
    {
        if (value.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("Timestamps must be in UTC (offset zero).", paramName);
        }

        return value;
    }

    public static void RequireGreaterThanZero(long value, string paramName)
    {
        if (value <= 0)
        {
            throw new ArgumentOutOfRangeException(paramName, value, "Value must be greater than zero.");
        }
    }

    public static void RequireGreaterThanOrEqualToZero(long value, string paramName)
    {
        if (value < 0)
        {
            throw new ArgumentOutOfRangeException(paramName, value, "Value must not be negative.");
        }
    }
}
