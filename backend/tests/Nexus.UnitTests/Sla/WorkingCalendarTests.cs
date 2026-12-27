using System.Diagnostics;
using System.Globalization;
using Nexus.Domain.Sla;

namespace Nexus.UnitTests.Sla;

/// <summary>Belgrade is one hour ahead of UTC in winter and two in summer. 4 January 2027 is a Monday.</summary>
public sealed class WorkingCalendarTests
{
    private static readonly DayOfWeek[] Weekdays =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    private static readonly DayOfWeek[] EveryDay = Enum.GetValues<DayOfWeek>();

    [Theory]
    // Inside one day, and up to the very end of it.
    [InlineData("2027-01-04T09:00", 60, "2027-01-04T10:00")]
    [InlineData("2027-01-04T09:00", 480, "2027-01-04T17:00")]
    // What does not fit goes on in the morning.
    [InlineData("2027-01-04T16:00", 120, "2027-01-05T10:00")]
    // Before opening, after closing and at the weekend, time starts with the next opening.
    [InlineData("2027-01-04T06:30", 60, "2027-01-04T10:00")]
    [InlineData("2027-01-04T17:00", 60, "2027-01-05T10:00")]
    [InlineData("2027-01-08T16:30", 60, "2027-01-11T09:30")]
    [InlineData("2027-01-09T12:00", 60, "2027-01-11T10:00")]
    // A week of work.
    [InlineData("2027-01-04T09:00", 2400, "2027-01-08T17:00")]
    [InlineData("2027-01-04T09:00", 2401, "2027-01-11T09:01")]
    public void Working_time_passes_only_during_working_hours(string from, int minutes, string expected) =>
        AssertMeasures(OfficeHours(), from, minutes, expected);

    [Theory]
    [InlineData("2027-01-05T16:00", 120, "2027-01-08T10:00")]
    [InlineData("2027-01-06T12:00", 60, "2027-01-08T10:00")]
    // A holiday at the weekend takes nothing away.
    [InlineData("2027-01-08T16:00", 120, "2027-01-11T10:00")]
    public void Holidays_are_skipped(string from, int minutes, string expected) =>
        AssertMeasures(OfficeHours("2027-01-06", "2027-01-07", "2027-01-09"), from, minutes, expected);

    [Theory]
    // Between Friday and Monday the clocks go forward or back. Office hours stay eight hours long.
    [InlineData("2027-03-26T16:00", 120, "2027-03-29T10:00")]
    [InlineData("2027-10-29T16:00", 120, "2027-11-01T10:00")]
    public void The_weekend_of_a_clock_change_does_not_move_office_hours(string from, int minutes, string expected) =>
        AssertMeasures(OfficeHours(), from, minutes, expected);

    [Theory]
    // 28 March 2027 has 23 hours and 31 October has 25. Real time is what counts.
    [InlineData("2027-03-28T00:00", 23 * 60, "2027-03-29T00:00")]
    [InlineData("2027-10-31T00:00", 25 * 60, "2027-11-01T00:00")]
    [InlineData("2027-03-28T01:30", 60, "2027-03-28T03:30")]
    public void Around_the_clock_a_day_has_as_many_hours_as_it_really_has(string from, int minutes, string expected) =>
        AssertMeasures(AroundTheClock(), from, minutes, expected);

    [Theory]
    // 22:00 to 06:00. The shift belongs to the evening on which it begins.
    [InlineData("2027-01-04T23:00", 120, "2027-01-05T01:00")]
    [InlineData("2027-01-05T05:00", 120, "2027-01-05T23:00")]
    // Friday's shift ends on Saturday morning, and there is none on Saturday and Sunday evening.
    [InlineData("2027-01-08T22:00", 480, "2027-01-09T06:00")]
    [InlineData("2027-01-09T05:00", 120, "2027-01-11T23:00")]
    // A holiday cancels the shift that begins on it, not the one that runs into it.
    [InlineData("2027-01-13T05:00", 120, "2027-01-14T23:00")]
    public void Hours_past_midnight_belong_to_the_day_they_begin_on(string from, int minutes, string expected) =>
        AssertMeasures(NightShift(Weekdays, "2027-01-13"), from, minutes, expected);

    [Theory]
    [InlineData("2027-03-27T22:00", 7)]
    [InlineData("2027-10-30T22:00", 9)]
    [InlineData("2027-01-09T22:00", 8)]
    public void A_night_shift_is_an_hour_shorter_or_longer_when_the_clocks_change(string start, int hours)
    {
        var from = Belgrade(start);

        Assert.Equal(TimeSpan.FromHours(hours), NightShift(EveryDay).Between(from, from.AddHours(12)));
    }

    [Fact]
    public void Working_hours_that_fall_into_the_skipped_hour_do_not_exist_on_that_day()
    {
        var calendar = new WorkingCalendar(Zone("Europe/Belgrade"), [new(DayOfWeek.Sunday, new(2, 10), new(2, 50))], []);

        Assert.Equal(TimeSpan.Zero, calendar.Between(Belgrade("2027-03-28T00:00"), Belgrade("2027-03-29T00:00")));
        Assert.Equal(TimeSpan.FromMinutes(40), calendar.Between(Belgrade("2027-03-21T00:00"), Belgrade("2027-03-22T00:00")));
    }

    [Theory]
    // The same instant is Monday morning in Tokyo, Sunday night in Belgrade and Sunday afternoon in New York.
    [InlineData("Asia/Tokyo", "2027-01-04T01:00Z")]
    [InlineData("Europe/Belgrade", "2027-01-04T09:00Z")]
    [InlineData("America/New_York", "2027-01-04T15:00Z")]
    public void Days_and_hours_follow_the_zone_of_the_calendar(string zone, string expected)
    {
        var calendar = new WorkingCalendar(Zone(zone), Weekly(Weekdays, new(9, 0), new(17, 0)), []);

        Assert.Equal(Utc(expected), calendar.Add(Utc("2027-01-03T22:30Z"), TimeSpan.FromHours(1)));
    }

    [Fact]
    public void A_break_is_not_working_time_and_overlapping_hours_count_once()
    {
        var zone = Zone("Europe/Belgrade");
        var withBreak = new WorkingCalendar(
            zone, [new(DayOfWeek.Monday, new(13, 0), new(17, 0)), new(DayOfWeek.Monday, new(9, 0), new(12, 0))], []);
        var overlapping = new WorkingCalendar(
            zone, [new(DayOfWeek.Monday, new(9, 0), new(15, 0)), new(DayOfWeek.Monday, new(12, 0), new(17, 0))], []);
        var monday = Belgrade("2027-01-04T00:00");

        Assert.Equal(TimeSpan.FromHours(7), withBreak.Between(monday, monday.AddDays(1)));
        Assert.Equal(Belgrade("2027-01-04T13:30"), withBreak.Add(Belgrade("2027-01-04T11:30"), TimeSpan.FromHours(1)));
        Assert.Equal(TimeSpan.FromHours(8), overlapping.Between(monday, monday.AddDays(1)));
    }

    [Fact]
    public void Nothing_passes_backwards_and_no_time_ends_where_it_starts()
    {
        var calendar = OfficeHours();
        var saturday = Belgrade("2027-01-09T12:00");

        Assert.Equal(TimeSpan.Zero, calendar.Between(saturday, saturday));
        Assert.Equal(TimeSpan.Zero, calendar.Between(saturday, saturday.AddDays(-5)));
        Assert.Equal(saturday, calendar.Add(saturday, TimeSpan.Zero));
        Assert.Equal(saturday, calendar.Add(saturday, TimeSpan.FromHours(-1)));
    }

    [Fact]
    public void A_deadline_that_is_never_reached_does_not_search_forever()
    {
        var zone = Zone("Europe/Belgrade");
        var from = Belgrade("2027-01-04T09:00");
        var watch = Stopwatch.StartNew();

        Assert.Null(new WorkingCalendar(zone, [], []).Add(from, TimeSpan.FromMinutes(1)));
        Assert.Null(new WorkingCalendar(zone, [new(DayOfWeek.Monday, new(9, 0), new(9, 1))], []).Add(from, TimeSpan.FromDays(365)));
        Assert.Null(OfficeHours().Add(from, TimeSpan.MaxValue));
        Assert.Equal(TimeSpan.Zero, new WorkingCalendar(zone, [], []).Between(from, from.AddYears(80)));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"It took {watch.Elapsed}.");
    }

    [Fact]
    public void A_year_long_target_is_still_found()
    {
        var from = Belgrade("2027-01-04T09:00");
        var due = AroundTheClock().Add(from, TimeSpan.FromDays(365));

        Assert.Equal(from.AddDays(365), due);
    }

    /// <summary>Counting in pieces, as pausing and recalculating do, must give what counting at once gives.</summary>
    [Fact]
    public void Time_measured_in_pieces_adds_up()
    {
        var random = new Random(20270104);
        WorkingCalendar[] calendars =
            [OfficeHours("2027-04-02", "2027-05-01"), NightShift(EveryDay, "2027-03-28"), AroundTheClock()];

        for (var i = 0; i < 2_000; i++)
        {
            var calendar = calendars[i % calendars.Length];
            var a = Utc("2027-03-20T00:00Z").AddSeconds(random.Next(0, 5_000_000));
            var b = a.AddSeconds(random.Next(0, 2_000_000));
            var c = b.AddSeconds(random.Next(0, 2_000_000));
            var target = TimeSpan.FromSeconds(random.Next(1, 500_000));

            Assert.Equal(calendar.Between(a, c), calendar.Between(a, b) + calendar.Between(b, c));

            var due = calendar.Add(a, target)!.Value;
            Assert.Equal(target, calendar.Between(a, due));
            // It is the first such moment.
            Assert.True(calendar.Between(a, due.AddSeconds(-1)) < target);
        }
    }

    private static void AssertMeasures(WorkingCalendar calendar, string from, int minutes, string expected)
    {
        var target = TimeSpan.FromMinutes(minutes);

        Assert.Equal(Belgrade(expected), calendar.Add(Belgrade(from), target));
        Assert.Equal(target, calendar.Between(Belgrade(from), Belgrade(expected)));
    }

    private static WorkingCalendar OfficeHours(params string[] holidays) =>
        new(Zone("Europe/Belgrade"), Weekly(Weekdays, new(9, 0), new(17, 0)), holidays.Select(Date));

    private static WorkingCalendar NightShift(DayOfWeek[] days, params string[] holidays) =>
        new(Zone("Europe/Belgrade"), Weekly(days, new(22, 0), new(6, 0)), holidays.Select(Date));

    private static WorkingCalendar AroundTheClock() =>
        new(Zone("Europe/Belgrade"), Weekly(EveryDay, TimeOnly.MinValue, TimeOnly.MinValue), []);

    private static IEnumerable<WorkingPeriod> Weekly(DayOfWeek[] days, TimeOnly opensAt, TimeOnly closesAt) =>
        days.Select(day => new WorkingPeriod(day, opensAt, closesAt));

    private static TimeZoneInfo Zone(string id) => TimeZoneInfo.FindSystemTimeZoneById(id);

    private static DateOnly Date(string value) => DateOnly.Parse(value, CultureInfo.InvariantCulture);

    private static DateTimeOffset Utc(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture);

    private static DateTimeOffset Belgrade(string local)
    {
        var time = DateTime.Parse(local, CultureInfo.InvariantCulture);
        return new DateTimeOffset(time, Zone("Europe/Belgrade").GetUtcOffset(time));
    }
}
