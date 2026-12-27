using Nexus.Domain.Enums;
using Nexus.Domain.Sla;

namespace Nexus.Domain.Entities;

/// <summary>
/// One target of one ticket: how much of it is used, and when it runs out. Apart from the ticket, because
/// keeping count must not raise the version that people editing the ticket depend on (ADR 0009).
/// </summary>
/// <remarks>
/// The deadline is worked out once and again only when something changes. While the clock is paused there is
/// none. A missed target stays missed, with the deadline it had.
/// </remarks>
public sealed class SlaTracking
{
    private SlaTracking() { }

    public Guid TicketId { get; private set; }

    public SlaKind Kind { get; private set; }

    /// <summary>What the time since <see cref="RunningSince"/> is measured in.</summary>
    public Guid? BusinessHoursId { get; private set; }

    /// <summary>Working time allowed.</summary>
    public TimeSpan Target { get; private set; }

    public int WarningPercent { get; private set; }

    /// <summary>Working time used up to <see cref="RunningSince"/>.</summary>
    public TimeSpan Consumed { get; private set; }

    public DateTimeOffset? RunningSince { get; private set; }

    public DateTimeOffset? PausedAt { get; private set; }

    /// <summary>From here on the deadline counts as approaching.</summary>
    public DateTimeOffset? WarnAt { get; private set; }

    public DateTimeOffset? DueAt { get; private set; }

    /// <summary>When the approaching deadline was announced.</summary>
    public DateTimeOffset? WarnedAt { get; private set; }

    /// <summary>The missed deadline, however much later that was noticed.</summary>
    public DateTimeOffset? BreachedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    internal static SlaTracking Start(Guid ticketId, SlaKind kind, SlaTerms terms, SlaPhase phase, DateTimeOffset now)
    {
        var tracking = new SlaTracking { TicketId = ticketId, Kind = kind };
        tracking.Enter(phase, terms, now);
        return tracking;
    }

    /// <summary>
    /// Brings the target in line with its ticket and its policy. What has been used stays used, whatever the
    /// new target or the new hours are, and only the rest is worked out again.
    /// </summary>
    /// <param name="terms">What the policy grants from now on. Nothing only when no time will be counted.</param>
    /// <param name="counted">The working hours that applied until now.</param>
    /// <param name="phase">What the ticket's status means for this target.</param>
    /// <param name="now">The present. <see cref="BreachIfDue"/> has to be asked first.</param>
    /// <returns>Whether anything is different now.</returns>
    internal bool Follow(SlaTerms? terms, WorkingCalendar? counted, SlaPhase phase, DateTimeOffset now)
    {
        if (CompletedAt is not null)
        {
            // The first response cannot happen again. A resolution is withdrawn when the ticket is reopened.
            if (phase == SlaPhase.Finished || Kind == SlaKind.FirstResponse)
            {
                return false;
            }

            CompletedAt = null;

            if (BreachedAt is null)
            {
                Enter(phase, terms!, now);
            }
        }
        else if (phase == SlaPhase.Finished)
        {
            Count(counted, now);
            PausedAt = null;
            CompletedAt = now;
        }
        else if (BreachedAt is null && terms is not null && !IsAsBefore(terms, counted, phase))
        {
            Count(counted, now);
            Enter(phase, terms, now);
        }
        else
        {
            return false;
        }

        return true;
    }

    /// <summary>Returns true when the deadline has passed and was not marked as missed before.</summary>
    public bool BreachIfDue(DateTimeOffset now)
    {
        if (CompletedAt is not null || BreachedAt is not null || DueAt is not { } dueAt || dueAt > now)
        {
            return false;
        }

        BreachedAt = dueAt;
        Consumed = Target;
        RunningSince = null;
        return true;
    }

    /// <summary>Returns true once, when the deadline is close and has not passed.</summary>
    public bool WarnIfClose(DateTimeOffset now)
    {
        if (CompletedAt is not null || BreachedAt is not null || WarnedAt is not null || WarnAt is not { } warnAt || warnAt > now)
        {
            return false;
        }

        WarnedAt = now;
        return true;
    }

    private bool IsAsBefore(SlaTerms terms, WorkingCalendar? counted, SlaPhase phase) =>
        phase == (PausedAt is null ? SlaPhase.Running : SlaPhase.Paused)
        && terms.BusinessHoursId == BusinessHoursId
        && terms.Target == Target
        && terms.WarningPercent == WarningPercent
        && ReferenceEquals(terms.Calendar, counted);

    private void Count(WorkingCalendar? calendar, DateTimeOffset now)
    {
        if (RunningSince is { } since && calendar is not null)
        {
            Consumed += calendar.Between(since, now);
        }

        RunningSince = null;
    }

    private void Enter(SlaPhase phase, SlaTerms terms, DateTimeOffset now)
    {
        BusinessHoursId = terms.BusinessHoursId;
        Target = terms.Target;
        WarningPercent = terms.WarningPercent;

        if (phase == SlaPhase.Running)
        {
            PausedAt = null;
            RunningSince = now;
            DueAt = terms.Calendar.Add(now, Target - Consumed);
            WarnAt = DueAt is null ? null : terms.Calendar.Add(now, (Target * WarningPercent / 100) - Consumed);
        }
        else
        {
            PausedAt ??= now;
            DueAt = null;
            WarnAt = null;
        }
    }
}
