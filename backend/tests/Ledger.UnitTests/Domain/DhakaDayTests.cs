using Ledger.Domain.Services;

namespace Ledger.UnitTests.Domain;

public class DhakaDayTests
{
    [Fact]
    public void StartOfDayUtc_IsPreviousUtcEvening()
    {
        // 2026-12-09 00:00 in Dhaka (UTC+6) is 2026-12-08 18:00 UTC.
        Assert.Equal(
            new DateTimeOffset(2026, 12, 8, 18, 0, 0, TimeSpan.Zero),
            DhakaDay.StartOfDayUtc(new DateOnly(2026, 12, 9)));
    }

    [Fact]
    public void GetDhakaDate_BoundaryIsAt1800Utc()
    {
        Assert.Equal(
            new DateOnly(2026, 12, 8),
            DhakaDay.GetDhakaDate(new DateTimeOffset(2026, 12, 8, 17, 59, 59, TimeSpan.Zero)));
        Assert.Equal(
            new DateOnly(2026, 12, 9),
            DhakaDay.GetDhakaDate(new DateTimeOffset(2026, 12, 8, 18, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void GetDhakaDate_AcceptsNonUtcOffsetInstants()
    {
        // 2026-12-09 01:30 at UTC+3 is still 2026-12-09 in Dhaka (05:30 local).
        Assert.Equal(
            new DateOnly(2026, 12, 9),
            DhakaDay.GetDhakaDate(new DateTimeOffset(2026, 12, 9, 1, 30, 0, TimeSpan.FromHours(3))));
    }

    [Theory]
    [InlineData(2026, 1, 1)]
    [InlineData(2024, 2, 29)] // leap day
    [InlineData(2026, 12, 9)]
    [InlineData(2026, 12, 31)]
    public void StartAndEndOfDay_RoundTrip(int year, int month, int day)
    {
        var date = new DateOnly(year, month, day);

        Assert.Equal(date, DhakaDay.GetDhakaDate(DhakaDay.StartOfDayUtc(date)));
        Assert.Equal(
            TimeSpan.FromHours(24),
            DhakaDay.EndOfDayUtcExclusive(date) - DhakaDay.StartOfDayUtc(date));
        // The final tick before the exclusive end still belongs to this
        // Dhaka date; the exclusive end itself starts the next date.
        Assert.Equal(
            date,
            DhakaDay.GetDhakaDate(DhakaDay.EndOfDayUtcExclusive(date).AddTicks(-1)));
        Assert.Equal(
            date.AddDays(1),
            DhakaDay.GetDhakaDate(DhakaDay.EndOfDayUtcExclusive(date)));
    }
}
