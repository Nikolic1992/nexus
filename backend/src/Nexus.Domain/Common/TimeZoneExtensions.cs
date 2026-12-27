namespace Nexus.Domain.Common;

/// <summary>
/// Turns the days of an organisation into instants. A day is not always 24 hours long, and midnight itself
/// can be skipped or repeated when the clocks change.
/// </summary>
public static class TimeZoneExtensions
{
    /// <summary>The first instant of the day.</summary>
    public static DateTimeOffset StartOfDay(this TimeZoneInfo zone, DateOnly date) =>
        zone.ToInstant(date.ToDateTime(TimeOnly.MinValue));

    /// <summary>
    /// The instant at which clocks show this time. A time that occurs twice means the first occurrence, and
    /// one that is skipped means the moment the clocks go on from there.
    /// </summary>
    public static DateTimeOffset ToInstant(this TimeZoneInfo zone, DateTime localTime)
    {
        var local = DateTime.SpecifyKind(localTime, DateTimeKind.Unspecified);

        if (zone.IsInvalidTime(local))
        {
            var lastValid = local;

            while (zone.IsInvalidTime(lastValid))
            {
                lastValid = lastValid.AddMinutes(-1);
            }

            return new DateTimeOffset(lastValid, zone.GetUtcOffset(lastValid)).AddMinutes(1).ToUniversalTime();
        }

        var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    public static DateTime ToLocalTime(this TimeZoneInfo zone, DateTimeOffset instant) =>
        TimeZoneInfo.ConvertTime(instant, zone).DateTime;

    public static DateOnly ToLocalDate(this TimeZoneInfo zone, DateTimeOffset instant) =>
        DateOnly.FromDateTime(zone.ToLocalTime(instant));
}
