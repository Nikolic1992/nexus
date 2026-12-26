using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Tickets;

/// <summary>A ticket joined with the names a list shows and sorts by.</summary>
internal sealed class TicketRow
{
    public required Ticket Ticket { get; init; }

    public required Department Department { get; init; }

    public required ApplicationUser Requester { get; init; }

    public Team? Team { get; init; }

    public ApplicationUser? Assignee { get; init; }
}

internal static class TicketSorting
{
    public const string Default = "-updatedAt";

    // Priority and status are stored as text, whose alphabetical order means nothing. Ascending priority
    // runs from Low to Critical, and status follows the lifecycle.
    public static readonly SortMap<TicketRow> Fields = new SortMap<TicketRow>()
        .Add("number", r => r.Ticket.Number)
        .Add("subject", r => r.Ticket.Subject)
        .Add("status", r =>
            r.Ticket.Status == TicketStatus.New ? 0
            : r.Ticket.Status == TicketStatus.Open ? 1
            : r.Ticket.Status == TicketStatus.Reopened ? 2
            : r.Ticket.Status == TicketStatus.InProgress ? 3
            : r.Ticket.Status == TicketStatus.PendingCustomer ? 4
            : r.Ticket.Status == TicketStatus.PendingInternal ? 5
            : r.Ticket.Status == TicketStatus.Resolved ? 6
            : 7)
        .Add("priority", r =>
            r.Ticket.Priority == TicketPriority.Critical ? 3
            : r.Ticket.Priority == TicketPriority.High ? 2
            : r.Ticket.Priority == TicketPriority.Medium ? 1
            : 0)
        .Add("department", r => r.Department.Name)
        .Add("requester", r => r.Requester.DisplayName)
        .Add("assignee", r => r.Assignee!.DisplayName, isMissing: r => r.Ticket.AssigneeId == null)
        .Add("dueAt", r => r.Ticket.DueAt, isMissing: r => r.Ticket.DueAt == null)
        .Add("createdAt", r => r.Ticket.CreatedAt)
        .Add("updatedAt", r => r.Ticket.UpdatedAt);
}

public sealed class ListTicketsHandler(IApplicationDbContext db, TicketFilter filter, TicketViewerReader viewers)
{
    public async Task<PagedResult<TicketListItem>> HandleAsync(
        Guid userId, TicketListQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var tickets = filter.Apply(viewer, query);
        var totalCount = await tickets.CountAsync(cancellationToken);

        var rows =
            from ticket in tickets
            join department in db.Departments on ticket.DepartmentId equals department.Id
            join requester in db.Users on ticket.RequesterId equals requester.Id
            from team in db.Teams.Where(t => t.Id == ticket.TeamId).DefaultIfEmpty()
            from assignee in db.Users.Where(u => u.Id == ticket.AssigneeId).DefaultIfEmpty()
            select new TicketRow
            {
                Ticket = ticket,
                Department = department,
                Requester = requester,
                Team = team,
                Assignee = assignee,
            };

        var page = await TicketSorting.Fields.Apply(rows, query.Sort, TicketSorting.Default)
            .ThenByDescending(r => r.Ticket.Id)
            .TakePage(query)
            .Select(r => new
            {
                r.Ticket.Id,
                r.Ticket.Number,
                r.Ticket.Subject,
                r.Ticket.Status,
                r.Ticket.Priority,
                Department = new NamedReference(r.Department.Id, r.Department.Name),
                Team = r.Team == null ? null : new NamedReference(r.Team.Id, r.Team.Name),
                Requester = new PersonReference(r.Requester.Id, r.Requester.DisplayName),
                Assignee = r.Assignee == null ? null : new PersonReference(r.Assignee.Id, r.Assignee.DisplayName),
                r.Ticket.DueAt,
                r.Ticket.CreatedAt,
                r.Ticket.UpdatedAt,
            })
            .ToListAsync(cancellationToken);

        return new PagedResult<TicketListItem>(
            [.. page.Select(t => new TicketListItem(
                t.Id, TicketNumber.Format(t.Number), t.Subject, t.Status, t.Priority, t.Department, t.Team,
                t.Requester, t.Assignee, t.DueAt, t.CreatedAt, t.UpdatedAt))],
            query.Page,
            query.PageSize,
            totalCount);
    }
}
