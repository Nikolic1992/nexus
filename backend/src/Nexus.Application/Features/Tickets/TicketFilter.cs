using Microsoft.EntityFrameworkCore;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Tickets;

/// <summary>
/// Turns the list's filters into a query over the tickets the viewer can see. Apart from the handler, so
/// that whatever else works on "the tickets in this view" selects exactly the same ones.
/// </summary>
public sealed class TicketFilter(IApplicationDbContext db, ITicketSql sql, TimeProvider timeProvider)
{
    public IQueryable<Ticket> Apply(TicketViewer viewer, TicketListQuery query)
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
            tickets = tickets.Where(t => t.TeamId != null && query.TeamId.Contains(t.TeamId.Value));
        }

        if (query.CategoryId.Length > 0)
        {
            tickets = tickets.Where(t => t.CategoryId != null && query.CategoryId.Contains(t.CategoryId.Value));
        }

        if (query.Assignee.Length > 0)
        {
            var includeUnassigned = query.Assignee.Contains(TicketListQuery.None);
            var people = query.Assignee.Where(v => v != TicketListQuery.None).Select(v => ToUserId(v, viewer)).ToArray();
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
            var now = timeProvider.GetUtcNow();
            tickets = tickets.Where(t =>
                t.DueAt < now && t.Status != TicketStatus.Resolved && t.Status != TicketStatus.Closed);
        }

        return string.IsNullOrWhiteSpace(query.Search) ? tickets : sql.Search(tickets, query.Search);
    }

    private static Guid ToUserId(string value, TicketViewer viewer) =>
        value == TicketListQuery.Me ? viewer.UserId : Guid.Parse(value);
}
