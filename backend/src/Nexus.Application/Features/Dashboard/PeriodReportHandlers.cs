using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Sla;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Dashboard;

/// <summary>The key figures: what came in and went out during the period, and what is open now.</summary>
public sealed class DashboardSummaryHandler(DashboardCache cache, TicketViewerReader viewers, TimeProvider timeProvider)
{
    public async Task<DashboardSummary> HandleAsync(Guid userId, DashboardQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var period = DashboardPeriod.Create(query, viewer.TimeZone, now);

        // Named anew when its shape changes: an entry of the version before can still be in Redis.
        return await cache.GetAsync(viewer, "summary-sla", period, async (db, ct) =>
        {
            var worksSomewhere = viewer.SeesWholeOrganization || viewer.DepartmentIds.Count > 0;
            var tickets = db.Tickets.VisibleTo(viewer);
            var open = await tickets
                .Unfinished()
                .GroupBy(_ => 1)
                .Select(g => new
                {
                    Count = g.Count(),
                    Unassigned = g.Count(t => t.AssigneeId == null),
                    Overdue = g.Count(t => t.DueAt < now),
                })
                .SingleOrDefaultAsync(ct);
            var (current, previous) = await ResolvedAsync(tickets, period, ct);

            return new DashboardSummary(
                PeriodInfo.Of(period),
                new ComparedCount(
                    await tickets.CreatedWithin(period.Start, period.End).CountAsync(ct),
                    await tickets.CreatedWithin(period.PreviousStart, period.PreviousEnd).CountAsync(ct)),
                new ComparedCount(current.Count, previous.Count),
                new ComparedDuration(current.Minutes, previous.Minutes),
                worksSomewhere ? await TargetsAsync(db, viewer, period, now, ct) : null,
                open?.Count ?? 0,
                open?.Unassigned ?? 0,
                open?.Overdue ?? 0,
                worksSomewhere ? await tickets.InSlaState(db, viewer, [SlaState.Breached], now).CountAsync(ct) : null,
                now);
        }, cancellationToken);
    }

    /// <summary>
    /// Only tickets of the departments the viewer works in. Targets are not for requesters, not even as a
    /// percentage of their own tickets.
    /// </summary>
    private static async Task<ComparedCompliance> TargetsAsync(
        IApplicationDbContext db,
        TicketViewer viewer,
        DashboardPeriod period,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var (start, end, previousStart, previousEnd) = (period.Start, period.End, period.PreviousStart, period.PreviousEnd);

        // All four numbers in one pass over the targets.
        var counts = await db.DecidedTargets(now)
            .Where(s => db.Tickets.HandledBy(viewer).Any(t => t.Id == s.TicketId))
            .Where(s => (s.MetAt >= previousStart && s.MetAt < end) || (s.MissedAt >= previousStart && s.MissedAt < end))
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Met = g.Count(s => s.MetAt >= start && s.MetAt < end),
                Missed = g.Count(s => s.MissedAt >= start && s.MissedAt < end),
                MetBefore = g.Count(s => s.MetAt >= previousStart && s.MetAt < previousEnd),
                MissedBefore = g.Count(s => s.MissedAt >= previousStart && s.MissedAt < previousEnd),
            })
            .SingleOrDefaultAsync(cancellationToken);

        return new ComparedCompliance(
            new SlaCount(counts?.Met ?? 0, counts?.Missed ?? 0),
            new SlaCount(counts?.MetBefore ?? 0, counts?.MissedBefore ?? 0));
    }

    private static async Task<((int Count, double? Minutes) Current, (int Count, double? Minutes) Previous)> ResolvedAsync(
        IQueryable<Ticket> tickets, DashboardPeriod period, CancellationToken cancellationToken)
    {
        // Named, so that the query has parameters and not the period.
        var (start, end, previousStart, previousEnd) = (period.Start, period.End, period.PreviousStart, period.PreviousEnd);
        var resolved = await tickets
            .ResolvedWithin(previousStart, end)
            .Where(t => t.ResolvedAt >= start || t.ResolvedAt < previousEnd)
            .GroupBy(t => t.ResolvedAt >= start)
            .Select(g => new
            {
                IsCurrent = g.Key,
                Count = g.Count(),
                Minutes = g.Average(t => (double?)(t.ResolvedAt!.Value - t.CreatedAt).TotalMinutes),
            })
            .ToDictionaryAsync(g => g.IsCurrent, g => (g.Count, g.Minutes), cancellationToken);

        return (resolved.GetValueOrDefault(true), resolved.GetValueOrDefault(false));
    }
}

/// <summary>Created and resolved tickets, and the time to resolve them, along the period.</summary>
public sealed class DashboardTrendsHandler(DashboardCache cache, TicketViewerReader viewers, TimeProvider timeProvider)
{
    public async Task<DashboardTrends> HandleAsync(Guid userId, DashboardQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var period = DashboardPeriod.Create(query, viewer.TimeZone, now);

        return await cache.GetAsync(viewer, "trends", period, async (db, ct) =>
        {
            var tickets = db.Tickets.VisibleTo(viewer);
            var starts = period.Buckets.Select(b => b.StartsAt).ToArray();

            var created = await tickets
                .CreatedWithin(period.Start, period.End)
                .GroupBy(t => SqlFunctions.WidthBucket(t.CreatedAt, starts))
                .Select(g => new { Position = g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Position, g => g.Count, ct);
            var resolved = await tickets
                .ResolvedWithin(period.Start, period.End)
                .GroupBy(t => SqlFunctions.WidthBucket(t.ResolvedAt!.Value, starts))
                .Select(g => new
                {
                    Position = g.Key,
                    Count = g.Count(),
                    Minutes = g.Average(t => (t.ResolvedAt!.Value - t.CreatedAt).TotalMinutes),
                })
                .ToDictionaryAsync(g => g.Position, ct);

            return new DashboardTrends(
                PeriodInfo.Of(period),
                period.BucketSize,
                [.. period.Buckets.Select((bucket, index) =>
                {
                    var done = resolved.GetValueOrDefault(index + 1);
                    return new TrendPoint(
                        bucket.From, bucket.To, bucket.StartsAt, created.GetValueOrDefault(index + 1), done?.Count ?? 0, done?.Minutes);
                })],
                now);
        }, cancellationToken);
    }
}

/// <summary>The tickets opened in the period by status, priority and department.</summary>
public sealed class DashboardBreakdownsHandler(DashboardCache cache, TicketViewerReader viewers, TimeProvider timeProvider)
{
    public async Task<DashboardBreakdowns> HandleAsync(Guid userId, DashboardQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var period = DashboardPeriod.Create(query, viewer.TimeZone, now);

        return await cache.GetAsync(viewer, "breakdowns", period, async (db, ct) =>
        {
            // One pass over the tickets, so the three lists always add up to the same total.
            var groups = await (
                from grouped in db.Tickets
                    .VisibleTo(viewer)
                    .CreatedWithin(period.Start, period.End)
                    .GroupBy(t => new { t.Status, t.Priority, t.DepartmentId })
                    .Select(g => new { g.Key.Status, g.Key.Priority, g.Key.DepartmentId, Count = g.Count() })
                join department in db.Departments on grouped.DepartmentId equals department.Id
                select new { grouped.Status, grouped.Priority, grouped.DepartmentId, department.Name, grouped.Count })
                .ToListAsync(ct);

            return new DashboardBreakdowns(
                PeriodInfo.Of(period),
                groups.Sum(g => g.Count),
                [.. Enum.GetValues<TicketStatus>().Select(s => new StatusCount(s, groups.Where(g => g.Status == s).Sum(g => g.Count)))],
                [.. Enum.GetValues<TicketPriority>().Select(p => new PriorityCount(p, groups.Where(g => g.Priority == p).Sum(g => g.Count)))],
                [.. groups
                    .GroupBy(g => new NamedReference(g.DepartmentId, g.Name))
                    .Select(g => new DepartmentCount(g.Key, g.Sum(x => x.Count)))
                    .OrderByDescending(d => d.Count).ThenBy(d => d.Department.Name, StringComparer.Ordinal)],
                now);
        }, cancellationToken);
    }
}

/// <summary>
/// What each agent resolved. Built from the periods of ownership, so handing over a finished ticket does not
/// hand over the credit for it.
/// </summary>
public sealed class DashboardPerformanceHandler(DashboardCache cache, TicketViewerReader viewers, TimeProvider timeProvider)
{
    public const int MaxAgents = 10;

    public async Task<DashboardPerformance> HandleAsync(Guid userId, DashboardQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var period = DashboardPeriod.Create(query, viewer.TimeZone, now);

        return await cache.GetAsync(viewer, "performance", period, async (db, ct) =>
        {
            var agents = await db.ReadAgentsAsync(viewer, period, ct);

            return new DashboardPerformance(
                PeriodInfo.Of(period),
                viewer.SeesWholeOrganization ? [] : viewer.DepartmentIds,
                agents.Count,
                [.. agents
                    .OrderByDescending(a => a.Resolved)
                    .ThenByDescending(a => a.Open)
                    .ThenBy(a => a.Agent.DisplayName, StringComparer.Ordinal)
                    .Take(MaxAgents)],
                now);
        }, cancellationToken);
    }
}

/// <summary>A target together with when it was met or missed. Neither, while its time is still running.</summary>
internal sealed class DecidedTarget
{
    public Guid TicketId { get; init; }

    public SlaKind Kind { get; init; }

    /// <summary>When it was completed, if that was in time.</summary>
    public DateTimeOffset? MetAt { get; init; }

    /// <summary>The deadline that passed first.</summary>
    public DateTimeOffset? MissedAt { get; init; }
}

internal static class SlaDecisions
{
    public static IQueryable<DecidedTarget> DecidedTargets(this IApplicationDbContext db, DateTimeOffset now) =>
        db.SlaTracking.Select(s => new DecidedTarget
        {
            TicketId = s.TicketId,
            Kind = s.Kind,
            MetAt = s.BreachedAt == null ? s.CompletedAt : null,
            MissedAt = s.BreachedAt != null || (s.CompletedAt == null && s.DueAt <= now) ? s.DueAt : null,
        });
}

/// <summary>The numbers of each agent for the dashboard and the report, so that the two cannot disagree.</summary>
internal static class AgentNumbers
{
    public static async Task<List<AgentPerformance>> ReadAgentsAsync(
        this IApplicationDbContext db, TicketViewer viewer, DashboardPeriod period, CancellationToken cancellationToken)
    {
        var tickets = db.Tickets.HandledBy(viewer);

        var resolved = await (
            from ticket in tickets.ResolvedWithin(period.Start, period.End)
            from assignment in db.TicketAssignments.Where(a =>
                a.TicketId == ticket.Id
                && a.StartedAt <= ticket.ResolvedAt
                && (a.EndedAt == null || a.EndedAt > ticket.ResolvedAt))
            group new { ticket.CreatedAt, ticket.ResolvedAt } by assignment.AssigneeId into owned
            select new
            {
                AgentId = owned.Key,
                Count = owned.Count(),
                Minutes = owned.Average(t => (t.ResolvedAt!.Value - t.CreatedAt).TotalMinutes),
            }).ToDictionaryAsync(g => g.AgentId, cancellationToken);
        var open = await tickets
            .Unfinished()
            .Where(t => t.AssigneeId != null)
            .GroupBy(t => t.AssigneeId!.Value)
            .Select(g => new { AgentId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.AgentId, g => g.Count, cancellationToken);

        var ids = resolved.Keys.Union(open.Keys).ToArray();
        var people = await db.Users
            .Where(u => ids.Contains(u.Id))
            .Select(u => new PersonReference(u.Id, u.DisplayName))
            .ToListAsync(cancellationToken);

        return people.ConvertAll(person =>
        {
            var done = resolved.GetValueOrDefault(person.Id);
            return new AgentPerformance(person, done?.Count ?? 0, done?.Minutes, open.GetValueOrDefault(person.Id));
        });
    }
}
