using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Interfaces;

namespace Nexus.Application.Features.Directory;

/// <summary>Somebody who asked the caller's departments for something.</summary>
/// <param name="OpenTickets">Neither resolved nor closed.</param>
/// <param name="Tickets">All of them. Only tickets of departments that the caller works in are counted.</param>
/// <param name="LastRequestAt">When the latest of them was opened.</param>
public sealed record CustomerItem
{
    public required Guid Id { get; init; }

    public required string DisplayName { get; init; }

    public required string Email { get; init; }

    public required bool IsActive { get; init; }

    public required int OpenTickets { get; init; }

    public required int Tickets { get; init; }

    public required DateTimeOffset LastRequestAt { get; init; }
}

public sealed record CustomerQuery : ManagedListQuery
{
    /// <summary>A part of the name or the email address.</summary>
    public string? Search { get; init; }
}

internal sealed class CustomerQueryValidator : AbstractValidator<CustomerQuery>
{
    public CustomerQueryValidator()
    {
        this.Managed(ListCustomersHandler.Sorting);
        RuleFor(q => q.Search).PersonSearch();
    }
}

/// <summary>
/// The people behind the tickets that the caller's departments handle. Somebody who has asked only other
/// departments does not appear, because even that would say something about their tickets.
/// </summary>
public sealed class ListCustomersHandler(IApplicationDbContext db, TicketViewerReader viewers)
{
    internal static readonly SortMap<CustomerItem> Sorting = new SortMap<CustomerItem>()
        .Add("name", c => c.DisplayName)
        .Add("email", c => c.Email)
        .Add("openTickets", c => c.OpenTickets)
        .Add("tickets", c => c.Tickets)
        .Add("lastRequestAt", c => c.LastRequestAt);

    public async Task<PagedResult<CustomerItem>> HandleAsync(
        Guid userId, CustomerQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var tickets = db.Tickets.AsNoTracking().HandledBy(viewer);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            // Asked first, by itself. PostgreSQL cannot tell how many people a part of a name fits. In one
            // statement it expects a single one, and then groups all tickets again for each of a hundred.
            var found = await db.Users.AsNoTracking()
                .Matching(query.Search)
                .Where(u => u.OrganizationId == viewer.OrganizationId && tickets.Any(t => t.RequesterId == u.Id))
                .Select(u => u.Id)
                .ToArrayAsync(cancellationToken);
            tickets = tickets.Where(t => found.Contains(t.RequesterId));
        }

        var customers =
            from counted in tickets
                .GroupBy(t => t.RequesterId)
                .Select(g => new
                {
                    Id = g.Key,
                    Open = g.Count(t => t.Status != Domain.Enums.TicketStatus.Resolved && t.Status != Domain.Enums.TicketStatus.Closed),
                    All = g.Count(),
                    Last = g.Max(t => t.CreatedAt),
                })
            join person in db.Users.AsNoTracking() on counted.Id equals person.Id
            select new CustomerItem
            {
                Id = person.Id,
                DisplayName = person.DisplayName,
                Email = person.Email!,
                IsActive = person.IsActive,
                OpenTickets = counted.Open,
                Tickets = counted.All,
                LastRequestAt = counted.Last,
            };

        var page = await Sorting.Apply(customers, query.Sort, "-lastRequestAt")
            .ThenBy(c => c.Id)
            .TakePage(query)
            .ToListAsync(cancellationToken);
        var total = await tickets.Select(t => t.RequesterId).Distinct().CountAsync(cancellationToken);

        return new PagedResult<CustomerItem>(page, query.Page, query.PageSize, total);
    }
}
