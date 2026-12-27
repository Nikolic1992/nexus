using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Dashboard;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Reports;

/// <summary>What came in and went out, how quickly, and what is left, for each department, team or category.</summary>
public sealed class ServiceReportHandler(DashboardCache cache, TicketViewerReader viewers, TimeProvider timeProvider)
{
    internal static readonly SortMap<ServiceReportRow> Sorting = new SortMap<ServiceReportRow>()
        .Add("name", r => r.Group == null ? "" : r.Group.Name, r => r.Group == null)
        .Add("created", r => r.Created)
        .Add("resolved", r => r.Resolved)
        .Add("averageResolution", r => r.AverageResolutionMinutes, r => r.AverageResolutionMinutes == null)
        .Add("firstResponse", r => Share(r.FirstResponse), r => Share(r.FirstResponse) == null)
        .Add("resolution", r => Share(r.Resolution), r => Share(r.Resolution) == null)
        .Add("open", r => r.Open);

    public async Task<ServiceReport> HandleAsync(Guid userId, ServiceReportQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var period = DashboardPeriod.Create(query, viewer.TimeZone, now);
        var whole = await cache.GetAsync(
            viewer,
            $"report-service-{query.GroupBy}",
            period,
            async (db, ct) => new Calculated(await ReadAsync(db, viewer, period, query.GroupBy, now, ct), now),
            cancellationToken);

        return new ServiceReport(
            PeriodInfo.Of(period),
            query.GroupBy,
            Total(whole.Rows),
            Sorting.Apply(whole.Rows.AsQueryable(), query.Sort, "-created,name")
                .ThenBy(r => r.Department)
                .ThenBy(r => r.Group == null ? Guid.Empty : r.Group.Id)
                .PageOf(query, whole.Rows.Count),
            whole.At);
    }

    private static double? Share(SlaCount count) =>
        count.Met + count.Missed == 0 ? null : (double)count.Met / (count.Met + count.Missed);

    private static ServiceReportRow Total(List<ServiceReportRow> rows)
    {
        var resolved = rows.Sum(r => r.Resolved);

        return new ServiceReportRow(
            null,
            null,
            rows.Sum(r => r.Created),
            resolved,
            resolved == 0 ? null : rows.Sum(r => (r.AverageResolutionMinutes ?? 0) * r.Resolved) / resolved,
            new SlaCount(rows.Sum(r => r.FirstResponse.Met), rows.Sum(r => r.FirstResponse.Missed)),
            new SlaCount(rows.Sum(r => r.Resolution.Met), rows.Sum(r => r.Resolution.Missed)),
            rows.Sum(r => r.Open));
    }

    private static async Task<List<ServiceReportRow>> ReadAsync(
        IApplicationDbContext db,
        TicketViewer viewer,
        DashboardPeriod period,
        ReportGrouping groupBy,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var (start, end) = (period.Start, period.End);
        var tickets = db.Tickets.HandledBy(viewer);

        var created = await Grouped(tickets.CreatedWithin(start, end), groupBy)
            .GroupBy(t => t.Key)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var resolved = await Grouped(tickets.ResolvedWithin(start, end), groupBy)
            .GroupBy(t => t.Key)
            .Select(g => new
            {
                g.Key,
                Count = g.Count(),
                Minutes = g.Average(t => (t.ResolvedAt!.Value - t.CreatedAt).TotalMinutes),
            })
            .ToListAsync(cancellationToken);
        var open = await Grouped(tickets.Unfinished(), groupBy)
            .GroupBy(t => t.Key)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var targets = await (
            from target in db.DecidedTargets(now)
            join ticket in Grouped(tickets, groupBy) on target.TicketId equals ticket.Id
            where (target.MetAt >= start && target.MetAt < end) || (target.MissedAt >= start && target.MissedAt < end)
            group target by new { ticket.Key, target.Kind } into decided
            select new
            {
                decided.Key.Key,
                decided.Key.Kind,
                Met = decided.Count(t => t.MetAt >= start && t.MetAt < end),
                Missed = decided.Count(t => t.MissedAt >= start && t.MissedAt < end),
            })
            .ToListAsync(cancellationToken);

        var keys = created.Select(g => g.Key)
            .Union(resolved.Select(g => g.Key)).Union(open.Select(g => g.Key)).Union(targets.Select(g => g.Key))
            .ToList();
        var names = await NamesAsync(db, groupBy, [.. keys.OfType<Guid>()], cancellationToken);

        return keys.ConvertAll(key =>
        {
            var done = resolved.Find(g => g.Key == key);
            var (name, department) = key is { } id ? names[id] : (null, null);

            return new ServiceReportRow(
                key is null ? null : new NamedReference(key.Value, name!),
                department,
                created.Find(g => g.Key == key)?.Count ?? 0,
                done?.Count ?? 0,
                done?.Minutes,
                Decided(SlaKind.FirstResponse),
                Decided(SlaKind.Resolution),
                open.Find(g => g.Key == key)?.Count ?? 0);

            SlaCount Decided(SlaKind kind)
            {
                var decided = targets.Find(g => g.Key == key && g.Kind == kind);
                return new SlaCount(decided?.Met ?? 0, decided?.Missed ?? 0);
            }
        });
    }

    private static IQueryable<GroupedTicket> Grouped(IQueryable<Ticket> tickets, ReportGrouping groupBy) => groupBy switch
    {
        ReportGrouping.Team => tickets.Select(t => new GroupedTicket
        {
            Id = t.Id,
            Key = t.TeamId,
            CreatedAt = t.CreatedAt,
            ResolvedAt = t.ResolvedAt,
        }),
        ReportGrouping.Category => tickets.Select(t => new GroupedTicket
        {
            Id = t.Id,
            Key = t.CategoryId,
            CreatedAt = t.CreatedAt,
            ResolvedAt = t.ResolvedAt,
        }),
        _ => tickets.Select(t => new GroupedTicket
        {
            Id = t.Id,
            Key = t.DepartmentId,
            CreatedAt = t.CreatedAt,
            ResolvedAt = t.ResolvedAt,
        }),
    };

    /// <summary>Also of groups that are no longer active: their numbers belong to the period all the same.</summary>
    private static async Task<Dictionary<Guid, (string Name, string? Department)>> NamesAsync(
        IApplicationDbContext db, ReportGrouping groupBy, Guid[] ids, CancellationToken cancellationToken)
    {
        var names = groupBy switch
        {
            ReportGrouping.Team =>
                from team in db.Teams
                join department in db.Departments on team.DepartmentId equals department.Id
                where ids.Contains(team.Id)
                select new { team.Id, team.Name, Department = (string?)department.Name },
            ReportGrouping.Category =>
                from category in db.TicketCategories
                join department in db.Departments on category.DepartmentId equals department.Id
                where ids.Contains(category.Id)
                select new { category.Id, category.Name, Department = (string?)department.Name },
            _ =>
                from department in db.Departments
                where ids.Contains(department.Id)
                select new { department.Id, department.Name, Department = (string?)null },
        };
        return await names.ToDictionaryAsync(n => n.Id, n => (n.Name, (string?)n.Department), cancellationToken);
    }

    private sealed class GroupedTicket
    {
        public Guid Id { get; init; }

        public Guid? Key { get; init; }

        public DateTimeOffset CreatedAt { get; init; }

        public DateTimeOffset? ResolvedAt { get; init; }
    }

    internal sealed record Calculated(List<ServiceReportRow> Rows, DateTimeOffset At);
}

/// <summary>The dashboard's table of agents, with all of them.</summary>
public sealed class AgentReportHandler(DashboardCache cache, TicketViewerReader viewers, TimeProvider timeProvider)
{
    internal static readonly SortMap<AgentPerformance> Sorting = new SortMap<AgentPerformance>()
        .Add("name", a => a.Agent.DisplayName)
        .Add("resolved", a => a.Resolved)
        .Add("averageResolution", a => a.AverageResolutionMinutes, a => a.AverageResolutionMinutes == null)
        .Add("open", a => a.Open);

    public async Task<AgentReport> HandleAsync(Guid userId, AgentReportQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var period = DashboardPeriod.Create(query, viewer.TimeZone, now);
        var whole = await cache.GetAsync(
            viewer,
            "report-agents",
            period,
            async (db, ct) => new Calculated(await db.ReadAgentsAsync(viewer, period, ct), now),
            cancellationToken);

        return new AgentReport(
            PeriodInfo.Of(period),
            Sorting.Apply(whole.Rows.AsQueryable(), query.Sort, "-resolved,-open,name")
                .ThenBy(a => a.Agent.Id)
                .PageOf(query, whole.Rows.Count),
            whole.At);
    }

    internal sealed record Calculated(List<AgentPerformance> Rows, DateTimeOffset At);
}

/// <summary>The backlog and the SLA along the period.</summary>
public sealed class TrendReportHandler(DashboardCache cache, TicketViewerReader viewers, TimeProvider timeProvider)
{
    public async Task<TrendReport> HandleAsync(Guid userId, DashboardQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var period = DashboardPeriod.Create(query, viewer.TimeZone, now);

        return await cache.GetAsync(viewer, "report-trends", period, async (db, ct) =>
        {
            var tickets = db.Tickets.HandledBy(viewer);
            var starts = period.Buckets.Select(b => b.StartsAt).ToArray();
            var (start, end) = (period.Start, period.End);

            // Whatever was opened before and not resolved by then. Every step adds and takes away.
            var backlog = await tickets.CreatedWithin(null, start)
                .CountAsync(t => t.ResolvedAt == null || t.ResolvedAt >= start, ct);
            var created = await tickets
                .CreatedWithin(start, end)
                .GroupBy(t => SqlFunctions.WidthBucket(t.CreatedAt, starts))
                .Select(g => new { Position = g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Position, g => g.Count, ct);
            var resolved = await tickets
                .ResolvedWithin(start, end)
                .GroupBy(t => SqlFunctions.WidthBucket(t.ResolvedAt!.Value, starts))
                .Select(g => new { Position = g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Position, g => g.Count, ct);
            var targets = db.DecidedTargets(now).Where(s => tickets.Any(t => t.Id == s.TicketId));
            var met = await targets
                .Where(s => s.MetAt >= start && s.MetAt < end)
                .GroupBy(s => SqlFunctions.WidthBucket(s.MetAt!.Value, starts))
                .Select(g => new { Position = g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Position, g => g.Count, ct);
            var missed = await targets
                .Where(s => s.MissedAt >= start && s.MissedAt < end)
                .GroupBy(s => SqlFunctions.WidthBucket(s.MissedAt!.Value, starts))
                .Select(g => new { Position = g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Position, g => g.Count, ct);

            var points = new List<TrendReportPoint>();

            foreach (var (index, bucket) in period.Buckets.Index())
            {
                var (opened, done) = (created.GetValueOrDefault(index + 1), resolved.GetValueOrDefault(index + 1));
                backlog += opened - done;
                points.Add(new TrendReportPoint(
                    bucket.From, bucket.To, bucket.StartsAt, opened, done, backlog,
                    new SlaCount(met.GetValueOrDefault(index + 1), missed.GetValueOrDefault(index + 1))));
            }

            return new TrendReport(PeriodInfo.Of(period), period.BucketSize, points, now);
        }, cancellationToken);
    }
}
