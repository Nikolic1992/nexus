using Microsoft.EntityFrameworkCore;
using Nexus.Application.Features.Sla;
using Nexus.Application.Interfaces;
using Nexus.Domain.Common;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Tickets;

/// <summary>
/// Turns the list's filters into a query over the tickets the viewer can see. Apart from the handler, so
/// that whatever else works on "the tickets in this view" selects exactly the same ones.
/// </summary>
public sealed class TicketFilter(IApplicationDbContext db, ITicketSql sql, TimeProvider timeProvider)
{
    public static readonly TimeSpan DueSoonWindow = TimeSpan.FromDays(7);

    public IQueryable<Ticket> Apply(TicketViewer viewer, TicketCriteria query)
    {
        var tickets = db.Tickets.AsNoTracking().VisibleTo(viewer);

        if (query.Status.Length > 0)
        {
            tickets = tickets.Where(t => query.Status.Contains(t.Status));
        }

        if (query.Priority.Length > 0)
        {
            tickets = tickets.Where(t => query.Priority.Contains(t.Priority));
        }

        if (query.DepartmentId.Length > 0)
        {
            tickets = tickets.Where(t => query.DepartmentId.Contains(t.DepartmentId));
        }

        if (query.TeamId.Length > 0)
        {
            var includeNoTeam = query.TeamId.Contains(TicketCriteria.None);
            var teams = query.TeamId.Where(v => v != TicketCriteria.None).Select(Guid.Parse).ToArray();
            tickets = tickets.Where(t =>
                (includeNoTeam && t.TeamId == null) || (t.TeamId != null && teams.Contains(t.TeamId.Value)));
        }

        if (query.CategoryId.Length > 0)
        {
            tickets = tickets.Where(t => t.CategoryId != null && query.CategoryId.Contains(t.CategoryId.Value));
        }

        if (query.Assignee.Length > 0)
        {
            var includeUnassigned = query.Assignee.Contains(TicketCriteria.None);
            var people = query.Assignee.Where(v => v != TicketCriteria.None).Select(v => ToUserId(v, viewer)).ToArray();
            tickets = tickets.Where(t =>
                (includeUnassigned && t.AssigneeId == null)
                || (t.AssigneeId != null && people.Contains(t.AssigneeId.Value)));
        }

        if (query.Requester is { } requester)
        {
            var requesterId = ToUserId(requester, viewer);
            tickets = tickets.Where(t => t.RequesterId == requesterId);
        }

        if (query.Tag.Length > 0)
        {
            var names = query.Tag.Select(Tag.Normalize).ToArray();
            tickets = tickets.Where(t => t.Tags.Any(tag => names.Contains(tag.Name)));
        }

        if (query.Watching)
        {
            tickets = tickets.Where(t => db.TicketWatchers.Any(w => w.TicketId == t.Id && w.UserId == viewer.UserId));
        }

        if (query.Overdue)
        {
            tickets = tickets.Unfinished().Overdue(timeProvider.GetUtcNow());
        }

        if (query.DueSoon)
        {
            var now = timeProvider.GetUtcNow();
            tickets = tickets.Unfinished().Where(t => t.DueAt >= now && t.DueAt < now + DueSoonWindow);
        }

        if (query.Sla.Length > 0)
        {
            tickets = tickets.InSlaState(db, viewer, query.Sla, timeProvider.GetUtcNow());
        }

        tickets = tickets
            .CreatedWithin(StartOf(query.CreatedFrom, viewer), EndOf(query.CreatedTo, viewer))
            .ResolvedWithin(StartOf(query.ResolvedFrom, viewer), EndOf(query.ResolvedTo, viewer));

        return string.IsNullOrWhiteSpace(query.Search) ? tickets : sql.Search(tickets, query.Search);
    }

    private static DateTimeOffset? StartOf(DateOnly? day, TicketViewer viewer) =>
        day is { } date ? viewer.TimeZone.StartOfDay(date) : null;

    private static DateTimeOffset? EndOf(DateOnly? day, TicketViewer viewer) => StartOf(day?.AddDays(1), viewer);

    private static Guid ToUserId(string value, TicketViewer viewer) =>
        value == TicketCriteria.Me ? viewer.UserId : Guid.Parse(value);
}

/// <summary>
/// Conditions that the list and the dashboard share, so that a number and the list behind it cannot drift
/// apart.
/// </summary>
internal static class TicketConditions
{
    public static IQueryable<Ticket> Unfinished(this IQueryable<Ticket> tickets) =>
        tickets.Where(t => t.Status != TicketStatus.Resolved && t.Status != TicketStatus.Closed);

    /// <summary>
    /// Whose due date has passed. Means something only for unfinished tickets. The due date is what somebody
    /// entered for this ticket; the deadlines of the SLA targets are another matter (<see cref="SlaState"/>).
    /// </summary>
    public static IQueryable<Ticket> Overdue(this IQueryable<Ticket> tickets, DateTimeOffset now) =>
        tickets.Where(t => t.DueAt < now);

    /// <param name="tickets">The tickets to choose from.</param>
    /// <param name="start">The first instant, or nothing for no limit.</param>
    /// <param name="end">The instant after the last one, or nothing for no limit.</param>
    public static IQueryable<Ticket> CreatedWithin(
        this IQueryable<Ticket> tickets, DateTimeOffset? start, DateTimeOffset? end)
    {
        tickets = start is null ? tickets : tickets.Where(t => t.CreatedAt >= start);
        return end is null ? tickets : tickets.Where(t => t.CreatedAt < end);
    }

    /// <summary>
    /// By the resolution that stands today. Reopening a ticket withdraws it, so such a ticket is not counted
    /// until it is resolved again.
    /// </summary>
    public static IQueryable<Ticket> ResolvedWithin(
        this IQueryable<Ticket> tickets, DateTimeOffset? start, DateTimeOffset? end)
    {
        tickets = start is null ? tickets : tickets.Where(t => t.ResolvedAt >= start);
        return end is null ? tickets : tickets.Where(t => t.ResolvedAt < end);
    }
}
