using Nexus.Application.Features.Tickets;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Sla;

/// <summary>How an unfinished ticket stands with its targets. The worst of them decides.</summary>
public enum SlaState
{
    Breached,
    AtRisk,
    OnTrack,
    Paused,
}

/// <summary>How a ticket stands, and which target runs out next. Null for people who do not work on it.</summary>
/// <param name="DueAt">Missing while the clock is paused, and when the hours never reach the target.</param>
/// <param name="RemainingMinutes">Working time that is left, for a paused clock.</param>
public sealed record TicketSla(SlaState State, SlaKind Kind, DateTimeOffset? DueAt, int? RemainingMinutes);

/// <param name="State">Null once the target is completed.</param>
/// <param name="IsMissed">Whether the deadline passed before it was completed, or without that.</param>
/// <param name="TargetMinutes">Working time allowed.</param>
public sealed record SlaTargetItem(
    SlaKind Kind,
    SlaState? State,
    bool IsMissed,
    int TargetMinutes,
    DateTimeOffset? DueAt,
    DateTimeOffset? CompletedAt,
    int? RemainingMinutes);

/// <summary>The open targets of one ticket, summed up by the database.</summary>
internal sealed class OpenTargets
{
    public required Guid TicketId { get; init; }

    /// <summary>The next deadline. Null while every clock is paused.</summary>
    public DateTimeOffset? DueAt { get; init; }

    public DateTimeOffset? WarnAt { get; init; }

    public required bool IsRunning { get; init; }
}

/// <summary>
/// The one definition of the states, once for rows in memory and once as a query. A deadline counts as
/// missed from its very moment on, whether or not the background job has already noticed.
/// </summary>
internal static class SlaStates
{
    public static SlaState? StateOf(SlaTracking target, DateTimeOffset now) => target switch
    {
        { CompletedAt: not null } => null,
        _ when target.DueAt <= now => SlaState.Breached,
        _ when target.WarnAt <= now => SlaState.AtRisk,
        { PausedAt: not null } => SlaState.Paused,
        _ => SlaState.OnTrack,
    };

    /// <summary>The worst state of all open targets, with the deadline that comes first.</summary>
    public static TicketSla? Summarize(IEnumerable<SlaTracking> targets, DateTimeOffset now)
    {
        var open = targets.Where(t => t.CompletedAt is null).OrderBy(t => t.DueAt ?? DateTimeOffset.MaxValue).ThenBy(t => t.Kind).ToList();

        return open.Count == 0
            ? null
            : new TicketSla(open.Min(t => StateOf(t, now))!.Value, open[0].Kind, open[0].DueAt, RemainingOf(open[0]));
    }

    public static SlaTargetItem ToItem(SlaTracking target, DateTimeOffset now) => new(
        target.Kind,
        StateOf(target, now),
        target.BreachedAt is not null || (target.CompletedAt is null && target.DueAt <= now),
        (int)target.Target.TotalMinutes,
        target.DueAt,
        target.CompletedAt,
        RemainingOf(target));

    /// <summary>
    /// One row for each ticket with an open target. Those are few, however many tickets there are, so it is
    /// quicker to add them all up once than to look for the targets of each ticket.
    /// </summary>
    public static IQueryable<OpenTargets> OpenTargets(this IApplicationDbContext db) => db.SlaTracking
        .Where(s => s.CompletedAt == null)
        .GroupBy(s => s.TicketId)
        .Select(g => new OpenTargets
        {
            TicketId = g.Key,
            DueAt = g.Min(s => s.DueAt),
            WarnAt = g.Min(s => s.WarnAt),
            IsRunning = g.Count(s => s.PausedAt == null) > 0,
        });

    /// <summary>
    /// Tickets in any of these states. Leaves out tickets that the viewer only requested, so that filtering
    /// tells them no more than the ticket does.
    /// </summary>
    public static IQueryable<Ticket> InSlaState(
        this IQueryable<Ticket> tickets, IApplicationDbContext db, TicketViewer viewer, SlaState[] states, DateTimeOffset now)
    {
        var (breached, atRisk, onTrack, paused) = (
            states.Contains(SlaState.Breached), states.Contains(SlaState.AtRisk),
            states.Contains(SlaState.OnTrack), states.Contains(SlaState.Paused));

        return tickets
            .Where(t => viewer.SeesWholeOrganization || viewer.DepartmentIds.Contains(t.DepartmentId))
            .Join(db.OpenTargets(), t => t.Id, o => o.TicketId, (t, o) => new
            {
                Ticket = t,
                IsBreached = o.DueAt <= now,
                IsAtRisk = o.WarnAt <= now,
                o.IsRunning,
            })
            .Where(x =>
                (breached && x.IsBreached)
                || (atRisk && !x.IsBreached && x.IsAtRisk)
                || (onTrack && !x.IsBreached && !x.IsAtRisk && x.IsRunning)
                || (paused && !x.IsBreached && !x.IsAtRisk && !x.IsRunning))
            .Select(x => x.Ticket);
    }

    private static int? RemainingOf(SlaTracking target) =>
        target is { PausedAt: not null, CompletedAt: null, BreachedAt: null }
            ? (int)Math.Ceiling(Math.Max(0, (target.Target - target.Consumed).TotalMinutes))
            : null;
}
