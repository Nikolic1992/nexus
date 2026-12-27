using System.Text.Json.Serialization;
using Nexus.Domain.Common;

namespace Nexus.Domain.Sla;

/// <summary>
/// Hours of work on one day of the week, in local time. When they end at or before the time they start, they
/// end on the next day: 22:00 to 06:00 is a night shift, and 00:00 to 00:00 a whole day.
/// </summary>
/// <remarks>Without the attributes, a period that somebody forgot to fill in would mean all of Sunday.</remarks>
public sealed record WorkingPeriod(
    [property: JsonRequired] DayOfWeek Day,
    [property: JsonRequired] TimeOnly OpensAt,
    [property: JsonRequired] TimeOnly ClosesAt);

/// <summary>
/// Measures time that passes only during working hours. Knows no clock: the same arguments always give the
/// same answer. What passes is real time, so a night shift is an hour longer when the clocks go back.
/// </summary>
/// <remarks>
/// Hours belong to the day on which they begin. A holiday therefore cancels the night shift that starts on
/// it, and not the end of the one from the evening before.
/// </remarks>
public sealed class WorkingCalendar
{
    /// <summary>How far ahead a deadline is searched for. Without a limit, a calendar without hours would never end.</summary>
    public const int HorizonDays = 5 * 366;

    private readonly TimeZoneInfo zone;
    private readonly ILookup<DayOfWeek, WorkingPeriod> periods;
    private readonly HashSet<DateOnly> holidays;

    public WorkingCalendar(TimeZoneInfo zone, IEnumerable<WorkingPeriod> periods, IEnumerable<DateOnly> holidays)
    {
        this.zone = zone;
        this.periods = periods.OrderBy(p => p.OpensAt).ToLookup(p => p.Day);
        this.holidays = [.. holidays];
    }

    /// <summary>The working time from one moment to a later one. Zero when the second is not later.</summary>
    public TimeSpan Between(DateTimeOffset from, DateTimeOffset to)
    {
        var total = TimeSpan.Zero;

        if (to <= from)
        {
            return total;
        }

        foreach (var (start, end) in SpansAfter(from, zone.ToLocalDate(to)))
        {
            if (start >= to)
            {
                break;
            }

            total += (end < to ? end : to) - start;
        }

        return total;
    }

    /// <summary>
    /// The first moment at which this much working time has passed. Null when that does not happen within
    /// <see cref="HorizonDays"/>.
    /// </summary>
    public DateTimeOffset? Add(DateTimeOffset from, TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero)
        {
            return from;
        }

        var remaining = duration;

        foreach (var (start, end) in SpansAfter(from, zone.ToLocalDate(from).AddDays(HorizonDays)))
        {
            var available = end - start;

            if (remaining <= available)
            {
                return start + remaining;
            }

            remaining -= available;
        }

        return null;
    }

    /// <summary>The parts of the working hours after a moment, in order and without overlaps.</summary>
    private IEnumerable<(DateTimeOffset Start, DateTimeOffset End)> SpansAfter(DateTimeOffset from, DateOnly lastDay)
    {
        var cursor = from.ToUniversalTime();

        // Last night's hours can reach into the first day.
        for (var day = zone.ToLocalDate(from).AddDays(-1); day <= lastDay; day = day.AddDays(1))
        {
            if (holidays.Contains(day))
            {
                continue;
            }

            foreach (var period in periods[day.DayOfWeek])
            {
                var closingDay = period.ClosesAt > period.OpensAt ? day : day.AddDays(1);
                var end = zone.ToInstant(closingDay.ToDateTime(period.ClosesAt));

                if (end <= cursor)
                {
                    continue;
                }

                var start = zone.ToInstant(day.ToDateTime(period.OpensAt));
                start = start > cursor ? start : cursor;

                if (start < end)
                {
                    yield return (start, end);
                    cursor = end;
                }
            }
        }
    }
}
