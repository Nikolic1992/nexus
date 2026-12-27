using System.Globalization;
using Nexus.Domain.Common;

namespace Nexus.UnitTests.Domain;

public sealed class TimeZoneExtensionsTests
{
    [Theory]
    [InlineData("Europe/Belgrade", "2027-01-15", "2027-01-14T23:00Z")]
    [InlineData("Europe/Belgrade", "2027-07-15", "2027-07-14T22:00Z")]
    // The clocks change at 02:00 or 03:00, so these days still begin with the old offset.
    [InlineData("Europe/Belgrade", "2027-03-28", "2027-03-27T23:00Z")]
    [InlineData("Europe/Belgrade", "2027-03-29", "2027-03-28T22:00Z")]
    [InlineData("Europe/Belgrade", "2026-10-25", "2026-10-24T22:00Z")]
    [InlineData("Europe/Belgrade", "2026-10-26", "2026-10-25T23:00Z")]
    // Midnight is skipped: the day begins at 01:00.
    [InlineData("Africa/Cairo", "2025-04-25", "2025-04-24T22:00Z")]
    // Midnight occurs twice: the day begins with the first one.
    [InlineData("America/Havana", "2025-11-02", "2025-11-02T04:00Z")]
    [InlineData("UTC", "2027-01-15", "2027-01-15T00:00Z")]
    public void A_day_begins_at_the_first_instant_that_has_its_date(string zoneId, string day, string expected)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var date = DateOnly.Parse(day, CultureInfo.InvariantCulture);

        var start = zone.StartOfDay(date);

        Assert.Equal(DateTimeOffset.Parse(expected, CultureInfo.InvariantCulture), start);
        Assert.Equal(TimeSpan.Zero, start.Offset);
        Assert.Equal(date, zone.ToLocalDate(start));
        // Windows records some changes a millisecond before midnight.
        Assert.Equal(date.AddDays(-1), zone.ToLocalDate(start.AddSeconds(-1)));
    }

    [Fact]
    public void A_skipped_time_means_the_moment_the_clocks_jump()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Belgrade");

        Assert.Equal(new DateTimeOffset(2027, 3, 28, 1, 0, 0, TimeSpan.Zero), zone.ToInstant(new DateTime(2027, 3, 28, 2, 40, 0)));
    }
}
