using Nexus.Domain.Common;
using Nexus.Domain.Exceptions;
using Nexus.Domain.Sla;

namespace Nexus.Domain.Entities;

/// <summary>
/// When a department works, in the time zone of the organisation. SLA targets count only this time.
/// Holidays belong to it, so one version covers both.
/// </summary>
public sealed class BusinessHours : Entity, IAuditable
{
    public const int NameMaxLength = 80;
    public const int MaxPeriods = 28;
    public const int MaxHolidays = 400;

    private readonly List<BusinessHoliday> holidays = [];

    private BusinessHours() { }

    public Guid OrganizationId { get; private set; }

    public string Name { get; private set; } = null!;

    public IReadOnlyList<WorkingPeriod> Periods { get; private set; } = [];

    public IReadOnlyCollection<BusinessHoliday> Holidays => holidays;

    public int Version { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static BusinessHours Create(Guid organizationId, string name, IReadOnlyList<WorkingPeriod> periods)
    {
        var hours = new BusinessHours { OrganizationId = organizationId };
        hours.Change(name, periods);
        return hours;
    }

    public void Change(string name, IReadOnlyList<WorkingPeriod> periods)
    {
        if (periods.Count is 0 or > MaxPeriods)
        {
            throw new DomainException("business_hours.invalid_periods", $"Enter 1 to {MaxPeriods} periods of work.");
        }

        Name = Guard.Text(name, NameMaxLength, "business_hours.invalid_name", "Name");
        Periods = [.. periods.OrderBy(p => p.Day).ThenBy(p => p.OpensAt)];
        Version++;
    }

    public void AddHoliday(DateOnly date, string name)
    {
        if (holidays.Exists(h => h.Date == date))
        {
            throw new DomainException("business_hours.holiday_exists", "There is already a holiday on this day.");
        }

        if (holidays.Count >= MaxHolidays)
        {
            throw new DomainException("business_hours.too_many_holidays", $"Keep {MaxHolidays} holidays or fewer.");
        }

        holidays.Add(BusinessHoliday.Create(Id, date, name));
        Version++;
    }

    /// <summary>Returns false when there is no such holiday.</summary>
    public bool RemoveHoliday(Guid holidayId)
    {
        if (holidays.RemoveAll(h => h.Id == holidayId) == 0)
        {
            return false;
        }

        Version++;
        return true;
    }

    public WorkingCalendar ToCalendar(TimeZoneInfo zone) => new(zone, Periods, holidays.Select(h => h.Date));
}

/// <summary>A day on which no work begins.</summary>
public sealed class BusinessHoliday : Entity
{
    public const int NameMaxLength = 80;

    private BusinessHoliday() { }

    public Guid BusinessHoursId { get; private set; }

    public DateOnly Date { get; private set; }

    public string Name { get; private set; } = null!;

    internal static BusinessHoliday Create(Guid businessHoursId, DateOnly date, string name) => new()
    {
        BusinessHoursId = businessHoursId,
        Date = date,
        Name = Guard.Text(name, NameMaxLength, "business_hours.invalid_holiday", "Name"),
    };
}
