using FluentValidation;
using Nexus.Application.Common;
using Nexus.Domain.Common;

namespace Nexus.Application.Features.Dashboard;

public enum DashboardRange
{
    Today,
    Last7Days,
    Last30Days,
    Last90Days,
    Custom,
}

public enum BucketSize
{
    Hour,
    Day,
    Week,
    Month,
}

/// <summary>Which days to report on. Ranges end today, by the organisation's calendar.</summary>
public sealed record DashboardQuery
{
    /// <summary>The default is Last30Days.</summary>
    public DashboardRange? Range { get; init; }

    /// <summary>First day of a Custom range.</summary>
    public DateOnly? From { get; init; }

    /// <summary>Last day of a Custom range, included.</summary>
    public DateOnly? To { get; init; }
}

internal sealed class DashboardQueryValidator : AbstractValidator<DashboardQuery>
{
    public DashboardQueryValidator()
    {
        RuleFor(q => q.Range).IsInEnum().WithMessage("Unknown range.");
        RuleFor(q => q.From).SensibleDate();
        RuleFor(q => q.To).SensibleDate();

        When(q => q.Range == DashboardRange.Custom, () =>
        {
            RuleFor(q => q.From).NotNull().WithMessage("Choose the first day.");
            RuleFor(q => q.To).NotNull().WithMessage("Choose the last day.");
            RuleFor(q => q.To)
                .Must((q, to) => to >= q.From).WithMessage("The last day must not be before the first.")
                .Must((q, to) => to < q.From || to?.DayNumber - q.From?.DayNumber < DashboardPeriod.MaxDays)
                .WithMessage($"Choose {DashboardPeriod.MaxDays} days or fewer.")
                .When(q => q.From is not null && q.To is not null, ApplyConditionTo.AllValidators);
        }).Otherwise(() =>
        {
            RuleFor(q => q.From).Null().WithMessage("Use this only with range=Custom.");
            RuleFor(q => q.To).Null().WithMessage("Use this only with range=Custom.");
        });
    }
}

/// <summary>One step on the time axis of a chart. Its days, both included, and the instant it starts.</summary>
public sealed record DashboardBucket(DateOnly From, DateOnly To, DateTimeOffset StartsAt);

/// <summary>
/// The chosen days as instants, divided into steps, together with the days before that they are compared to.
/// </summary>
public sealed record DashboardPeriod
{
    public const int MaxDays = 366;

    private const int MaxDaysAsDays = 31;
    private const int MaxDaysAsWeeks = 183;

    private DashboardPeriod() { }

    public required TimeZoneInfo TimeZone { get; init; }

    public required DateOnly Today { get; init; }

    public required DateOnly From { get; init; }

    public required DateOnly To { get; init; }

    public required DateTimeOffset Start { get; init; }

    /// <summary>The first instant after the period.</summary>
    public required DateTimeOffset End { get; init; }

    public required DateTimeOffset PreviousStart { get; init; }

    /// <summary>
    /// A period that is still running is compared with an equally long part of the one before. Otherwise
    /// every morning would look like a slump.
    /// </summary>
    public required DateTimeOffset PreviousEnd { get; init; }

    public required BucketSize BucketSize { get; init; }

    public required IReadOnlyList<DashboardBucket> Buckets { get; init; }

    public static DashboardPeriod Create(DashboardQuery query, TimeZoneInfo timeZone, DateTimeOffset now)
    {
        var localNow = timeZone.ToLocalTime(now);
        var today = DateOnly.FromDateTime(localNow);
        var (from, to) = query switch
        {
            { Range: DashboardRange.Custom, From: { } first, To: { } last } => (first, last),
            { Range: DashboardRange.Today } => (today, today),
            { Range: DashboardRange.Last7Days } => (today.AddDays(-6), today),
            { Range: DashboardRange.Last90Days } => (today.AddDays(-89), today),
            _ => (today.AddDays(-29), today),
        };

        // Needs the organisation's date, so it cannot be checked together with the rest of the request.
        if (to > today)
        {
            throw new RequestValidationException("to", "Choose a day that is not in the future.");
        }

        var days = to.DayNumber - from.DayNumber + 1;
        var start = timeZone.StartOfDay(from);
        var end = timeZone.StartOfDay(to.AddDays(1));
        var size = days switch
        {
            1 => BucketSize.Hour,
            <= MaxDaysAsDays => BucketSize.Day,
            <= MaxDaysAsWeeks => BucketSize.Week,
            _ => BucketSize.Month,
        };

        return new DashboardPeriod
        {
            TimeZone = timeZone,
            Today = today,
            From = from,
            To = to,
            Start = start,
            End = end,
            PreviousStart = timeZone.StartOfDay(from.AddDays(-days)),
            PreviousEnd = now < end ? timeZone.ToInstant(localNow.AddDays(-days)) : start,
            BucketSize = size,
            Buckets = size == BucketSize.Hour
                ? [.. Hours(from, start, now < end ? now : end.AddTicks(-1))]
                : [.. Days(from, to, size, timeZone)],
        };
    }

    /// <summary>
    /// Counts elapsed hours, so a day on which the clocks change has 23 or 25 of them. Hours that have not
    /// begun are left out: a line that falls to zero would claim that nothing happened in them.
    /// </summary>
    private static IEnumerable<DashboardBucket> Hours(DateOnly day, DateTimeOffset start, DateTimeOffset last)
    {
        for (var hour = start; hour <= last; hour = hour.AddHours(1))
        {
            yield return new DashboardBucket(day, day, hour);
        }
    }

    /// <summary>Weeks begin on Monday. The first and the last step may be shorter than the others.</summary>
    private static IEnumerable<DashboardBucket> Days(DateOnly from, DateOnly to, BucketSize size, TimeZoneInfo timeZone)
    {
        for (var first = from; first <= to;)
        {
            var next = size switch
            {
                BucketSize.Week => first.AddDays(7 - (((int)first.DayOfWeek + 6) % 7)),
                BucketSize.Month => new DateOnly(first.Year, first.Month, 1).AddMonths(1),
                _ => first.AddDays(1),
            };
            var last = next > to ? to : next.AddDays(-1);

            yield return new DashboardBucket(first, last, timeZone.StartOfDay(first));
            first = next;
        }
    }
}
