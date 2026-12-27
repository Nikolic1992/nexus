using System.Globalization;
using Nexus.Application.Common;
using Nexus.Application.Features.Dashboard;

namespace Nexus.UnitTests.Application;

public sealed class DashboardPeriodTests
{
    private static readonly TimeZoneInfo Belgrade = TimeZoneInfo.FindSystemTimeZoneById("Europe/Belgrade");

    [Theory]
    [InlineData(null, "2026-12-29", BucketSize.Day, 30)]
    [InlineData(DashboardRange.Today, "2027-01-27", BucketSize.Hour, 1)]
    [InlineData(DashboardRange.Last7Days, "2027-01-21", BucketSize.Day, 7)]
    [InlineData(DashboardRange.Last30Days, "2026-12-29", BucketSize.Day, 30)]
    [InlineData(DashboardRange.Last90Days, "2026-10-30", BucketSize.Week, 14)]
    public void Ranges_end_today_by_the_calendar_of_the_organisation(
        DashboardRange? range, string from, BucketSize size, int buckets)
    {
        // Still the 26th in London, already the 27th in Belgrade.
        var period = DashboardPeriod.Create(new DashboardQuery { Range = range }, Belgrade, Instant("2027-01-26T23:30Z"));

        Assert.Equal(Day("2027-01-27"), period.Today);
        Assert.Equal((Day(from), Day("2027-01-27")), (period.From, period.To));
        Assert.Equal(Instant("2027-01-27T23:00Z"), period.End);
        Assert.Equal((size, buckets), (period.BucketSize, period.Buckets.Count));
    }

    [Fact]
    public void A_running_period_is_compared_with_the_same_part_of_the_one_before()
    {
        var now = Instant("2027-01-27T09:15Z");

        var today = DashboardPeriod.Create(new DashboardQuery { Range = DashboardRange.Today }, Belgrade, now);
        var week = DashboardPeriod.Create(new DashboardQuery { Range = DashboardRange.Last7Days }, Belgrade, now);

        Assert.Equal((Instant("2027-01-25T23:00Z"), Instant("2027-01-26T09:15Z")), (today.PreviousStart, today.PreviousEnd));
        Assert.Equal((Instant("2027-01-13T23:00Z"), Instant("2027-01-20T09:15Z")), (week.PreviousStart, week.PreviousEnd));
    }

    [Fact]
    public void A_finished_period_is_compared_with_the_whole_one_before()
    {
        var period = Custom("2027-01-04", "2027-01-10", "2027-01-27T09:15Z");

        Assert.Equal((Instant("2026-12-27T23:00Z"), period.Start), (period.PreviousStart, period.PreviousEnd));
    }

    [Fact]
    public void The_same_time_of_day_counts_across_a_clock_change()
    {
        // Summer time began on the 28th. Ten o'clock was 09:00 UTC before and is 08:00 UTC now.
        var period = DashboardPeriod.Create(
            new DashboardQuery { Range = DashboardRange.Today }, Belgrade, Instant("2027-03-28T08:00Z"));

        Assert.Equal(Instant("2027-03-27T09:00Z"), period.PreviousEnd);
    }

    [Theory]
    [InlineData("2027-03-27", 24)]
    [InlineData("2027-03-28", 23)]
    [InlineData("2026-10-25", 25)]
    public void A_day_has_as_many_hours_as_it_really_had(string day, int hours)
    {
        var period = Custom(day, day, "2027-06-01T09:00Z");

        Assert.Equal((BucketSize.Hour, hours), (period.BucketSize, period.Buckets.Count));
        Assert.Equal(period.Start, period.Buckets[0].StartsAt);
        Assert.Equal(period.End, period.Buckets[^1].StartsAt.AddHours(1));
    }

    [Fact]
    public void Hours_that_have_not_begun_are_left_out()
    {
        var period = DashboardPeriod.Create(
            new DashboardQuery { Range = DashboardRange.Today }, Belgrade, Instant("2027-01-27T09:15Z"));

        Assert.Equal(11, period.Buckets.Count);
        Assert.Equal(Instant("2027-01-27T09:00Z"), period.Buckets[^1].StartsAt);
    }

    [Fact]
    public void Weeks_begin_on_monday_and_are_cut_at_both_ends()
    {
        var period = Custom("2026-12-02", "2027-01-05", "2027-01-27T09:15Z");

        Assert.Equal(BucketSize.Week, period.BucketSize);
        Assert.Equal(
            ["2026-12-02 2026-12-06", "2026-12-07 2026-12-13", "2026-12-14 2026-12-20", "2026-12-21 2026-12-27",
                "2026-12-28 2027-01-03", "2027-01-04 2027-01-05"],
            period.Buckets.Select(b => $"{b.From:yyyy-MM-dd} {b.To:yyyy-MM-dd}"));
    }

    [Theory]
    [InlineData("2026-12-01", "2026-12-31", BucketSize.Day, 31)]
    [InlineData("2026-12-01", "2027-01-01", BucketSize.Week, 5)]
    [InlineData("2026-01-15", "2026-07-16", BucketSize.Week, 27)]
    [InlineData("2026-01-15", "2026-07-17", BucketSize.Month, 7)]
    [InlineData("2026-01-20", "2027-01-20", BucketSize.Month, 13)]
    public void Steps_leave_no_gap_and_grow_with_the_period(string from, string to, BucketSize size, int count)
    {
        var period = Custom(from, to, "2027-01-27T09:15Z");

        Assert.Equal((size, count), (period.BucketSize, period.Buckets.Count));
        Assert.Equal((period.From, period.To), (period.Buckets[0].From, period.Buckets[^1].To));
        Assert.All(
            period.Buckets.Zip(period.Buckets.Skip(1)),
            pair => Assert.Equal(pair.First.To.AddDays(1), pair.Second.From));
        Assert.All(period.Buckets, b => Assert.Equal(b.From, DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(b.StartsAt, Belgrade).DateTime)));
    }

    [Fact]
    public void Tomorrow_cannot_be_reported_on()
    {
        // The 28th has begun nowhere near Belgrade, although it is that day in Sydney.
        var exception = Assert.Throws<RequestValidationException>(() => Custom("2027-01-20", "2027-01-28", "2027-01-27T20:00Z"));

        Assert.Equal("to", exception.Field);
    }

    private static DashboardPeriod Custom(string from, string to, string now) => DashboardPeriod.Create(
        new DashboardQuery { Range = DashboardRange.Custom, From = Day(from), To = Day(to) }, Belgrade, Instant(now));

    private static DateOnly Day(string text) => DateOnly.Parse(text, CultureInfo.InvariantCulture);

    private static DateTimeOffset Instant(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);
}
