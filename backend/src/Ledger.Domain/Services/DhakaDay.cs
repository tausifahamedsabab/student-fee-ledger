namespace Ledger.Domain.Services;

/// <summary>
/// Business-day calculations for Asia/Dhaka (UTC+06:00, no daylight saving
/// since 2009). Project rule: all timestamps are stored as timestamptz in
/// UTC, but a business "day" (e.g. the daily collection report) is the
/// calendar day in Asia/Dhaka. These helpers convert between the two
/// without depending on the server's local timezone.
/// </summary>
public static class DhakaDay
{
    public const string TimeZoneId = "Asia/Dhaka";

    private static readonly TimeZoneInfo Zone = ResolveZone();

    /// <summary>The Asia/Dhaka zone used for business-day calculations.</summary>
    public static TimeZoneInfo ZoneInfo => Zone;

    /// <summary>The Dhaka calendar date containing the given instant.</summary>
    public static DateOnly GetDhakaDate(DateTimeOffset utcInstant)
    {
        var dhakaInstant = TimeZoneInfo.ConvertTime(utcInstant, Zone);
        return DateOnly.FromDateTime(dhakaInstant.DateTime);
    }

    /// <summary>
    /// The UTC instant at which the given Dhaka business day starts
    /// (00:00 in Asia/Dhaka). E.g. 2026-12-09 starts at 2026-12-08T18:00:00Z.
    /// </summary>
    public static DateTimeOffset StartOfDayUtc(DateOnly dhakaDate)
    {
        var wallClock = DateTime.SpecifyKind(dhakaDate.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        var utc = TimeZoneInfo.ConvertTimeToUtc(wallClock, Zone);
        return new DateTimeOffset(utc, TimeSpan.Zero);
    }

    /// <summary>
    /// The UTC instant at which the given Dhaka business day ends
    /// (exclusive): midnight at the start of the next Dhaka day. Use with
    /// a half-open range <c>[StartOfDayUtc, EndOfDayUtcExclusive)</c>.
    /// </summary>
    public static DateTimeOffset EndOfDayUtcExclusive(DateOnly dhakaDate)
        => StartOfDayUtc(dhakaDate.AddDays(1));

    private static TimeZoneInfo ResolveZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            // Fall back to a fixed UTC+06:00 zone. Bangladesh has not
            // observed daylight saving time since 2009, so a fixed offset
            // is correct for all current business dates.
            return TimeZoneInfo.CreateCustomTimeZone(
                TimeZoneId,
                TimeSpan.FromHours(6),
                "Asia/Dhaka (UTC+06:00)",
                "Asia/Dhaka");
        }
    }
}
