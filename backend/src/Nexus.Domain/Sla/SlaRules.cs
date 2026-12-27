using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Domain.Sla;

public enum SlaPhase
{
    Running,

    /// <summary>Nobody here can do anything, so the clock stands still.</summary>
    Paused,
    Finished,
}

/// <summary>What a policy grants for one target, with the calendar it is measured in.</summary>
public sealed record SlaTerms(Guid BusinessHoursId, WorkingCalendar Calendar, TimeSpan Target, int WarningPercent);

/// <summary>What has to be known about a ticket to measure it.</summary>
/// <param name="IsAnswered">Whether somebody other than the requester has replied in public.</param>
public sealed record SlaSubject(
    Guid TicketId, Guid DepartmentId, TicketPriority Priority, TicketStatus Status, bool IsAnswered);

/// <param name="Added">New targets, which are not saved yet.</param>
/// <param name="Changed">Targets that are different now, the missed ones among them.</param>
/// <param name="Removed">Targets that no policy asks for any more.</param>
/// <param name="Missed">Targets that turned out to be missed.</param>
public sealed record SlaChanges(
    IReadOnlyList<SlaTracking> Added,
    IReadOnlyList<SlaTracking> Changed,
    IReadOnlyList<SlaTracking> Removed,
    IReadOnlyList<SlaTracking> Missed);

/// <summary>The policies of an organisation, and how they apply to a ticket.</summary>
public sealed class SlaRules(IReadOnlyCollection<SlaPolicy> policies, IReadOnlyDictionary<Guid, WorkingCalendar> calendars)
{
    private static readonly SlaKind[] Kinds = Enum.GetValues<SlaKind>();

    /// <summary>The department's own policy, or the general one.</summary>
    public SlaPolicy? PolicyFor(Guid departmentId) =>
        policies.FirstOrDefault(p => p.DepartmentId == departmentId) ?? policies.FirstOrDefault(p => p.DepartmentId is null);

    /// <summary>
    /// Brings a ticket's targets in line with the ticket and the policies. A ticket without targets gets
    /// them now, and the full time from now on.
    /// </summary>
    /// <param name="ticket">The ticket as it is after the change.</param>
    /// <param name="tracking">All of its targets.</param>
    /// <param name="now">The present.</param>
    /// <param name="previous">The calendars that applied until now, when they are being changed.</param>
    public SlaChanges Follow(
        SlaSubject ticket,
        IReadOnlyCollection<SlaTracking> tracking,
        DateTimeOffset now,
        IReadOnlyDictionary<Guid, WorkingCalendar>? previous = null)
    {
        var added = new List<SlaTracking>();
        var changed = new List<SlaTracking>();
        var removed = new List<SlaTracking>();
        var missed = new List<SlaTracking>();
        var policy = PolicyFor(ticket.DepartmentId);

        foreach (var kind in Kinds)
        {
            var phase = PhaseOf(ticket, kind);
            var existing = tracking.FirstOrDefault(t => t.Kind == kind);
            var terms = policy?.MinutesFor(ticket.Priority, kind) is { } minutes
                ? new SlaTerms(policy.BusinessHoursId, calendars[policy.BusinessHoursId], TimeSpan.FromMinutes(minutes), policy.WarningPercent)
                : null;

            if (existing is null)
            {
                if (terms is not null && phase != SlaPhase.Finished)
                {
                    added.Add(SlaTracking.Start(ticket.TicketId, kind, terms, phase, now));
                }

                continue;
            }

            var isMissed = existing.BreachIfDue(now);

            if (isMissed)
            {
                missed.Add(existing);
            }

            var isOpen = phase != SlaPhase.Finished && (kind == SlaKind.Resolution || existing.CompletedAt is null);

            // What was missed remains on record. Nothing else is worth keeping once no policy asks for it.
            if (terms is null && isOpen && existing.BreachedAt is null)
            {
                removed.Add(existing);
                continue;
            }

            var counted = existing.BusinessHoursId is { } id ? (previous ?? calendars).GetValueOrDefault(id) : null;

            if (existing.Follow(terms, counted, phase, now) || isMissed)
            {
                changed.Add(existing);
            }
        }

        return new SlaChanges(added, changed, removed, missed);
    }

    /// <summary>
    /// Waiting for the requester stops the resolution clock, not the one for the first response: until
    /// somebody has answered, there is nothing to wait for.
    /// </summary>
    private static SlaPhase PhaseOf(SlaSubject ticket, SlaKind kind) => ticket.Status switch
    {
        TicketStatus.Resolved or TicketStatus.Closed => SlaPhase.Finished,
        _ when kind == SlaKind.FirstResponse && ticket.IsAnswered => SlaPhase.Finished,
        TicketStatus.PendingCustomer when kind == SlaKind.Resolution => SlaPhase.Paused,
        _ => SlaPhase.Running,
    };
}
