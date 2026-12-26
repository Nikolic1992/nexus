using Microsoft.EntityFrameworkCore;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Infrastructure.Persistence;

/// <summary>
/// Fills a demonstration organisation with team memberships and tickets. Runs only together with the
/// demonstration accounts, and each part only while the organisation has nothing of its kind, so it
/// neither repeats itself nor mixes with real data.
/// </summary>
public sealed class DemoDataSeeder(NexusDbContext db, ITicketSql sql, TimeProvider timeProvider)
{
    private static readonly (string Person, string Department, string Team)[] Memberships =
    [
        ("manager", "IT", "Service Desk"),
        ("manager", "IT", "Infrastructure"),
        ("manager", "OPS", "Facilities"),
        ("agent", "IT", "Service Desk"),
        ("tomas.novak", "IT", "Service Desk"),
        ("tomas.novak", "IT", "Infrastructure"),
        ("ingrid.solberg", "HR", "People Operations"),
        ("ingrid.solberg", "HR", "Recruiting"),
        ("leila.haddad", "FIN", "Accounts Payable"),
        ("leila.haddad", "FIN", "Payroll"),
        ("jonas.weber", "OPS", "Facilities"),
        ("jonas.weber", "OPS", "Logistics"),
        ("priya.nair", "CS", "Customer Care"),
    ];

    /// <param name="organizationId">The organisation to fill.</param>
    /// <param name="people">Identifiers of the demonstration accounts by the part of the address before the "@".</param>
    /// <param name="cancellationToken">Stops the work. Nothing is kept in that case.</param>
    public Task<bool> SeedAsync(
        Guid organizationId, IReadOnlyDictionary<string, Guid> people, CancellationToken cancellationToken) =>
        db.ExecuteInTransactionAsync(
            async ct =>
            {
                var names = await db.Users
                    .Where(u => u.OrganizationId == organizationId)
                    .ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
                var directory = new Directory(
                    await db.Departments.Where(d => d.OrganizationId == organizationId).ToListAsync(ct),
                    await db.Teams.ToListAsync(ct),
                    await db.TicketCategories.ToListAsync(ct),
                    people,
                    names);

                await SeedMembershipsAsync(organizationId, directory, ct);
                await SeedTicketsAsync(organizationId, directory, ct);
                return true;
            },
            cancellationToken);

    private async Task SeedMembershipsAsync(Guid organizationId, Directory directory, CancellationToken cancellationToken)
    {
        var hasMembers = await (
            from member in db.TeamMembers
            join user in db.Users on member.UserId equals user.Id
            where user.OrganizationId == organizationId
            select member).AnyAsync(cancellationToken);

        if (hasMembers)
        {
            return;
        }

        foreach (var (person, department, team) in Memberships)
        {
            if (directory.Team(directory.Department(department)?.Id, team) is { } found)
            {
                db.TeamMembers.Add(TeamMember.Create(found.Id, directory.People[person]));
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedTicketsAsync(Guid organizationId, Directory directory, CancellationToken cancellationToken)
    {
        if (await db.Tickets.AnyAsync(t => t.OrganizationId == organizationId, cancellationToken))
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var ids = new List<Guid?>();

        foreach (var demo in DemoTickets.All)
        {
            ids.Add(directory.Department(demo.Department) is { } department
                ? await SeedTicketAsync(organizationId, demo, department, directory, now, cancellationToken)
                : null);
        }

        foreach (var (first, second) in DemoTickets.Related)
        {
            if (ids[first] is { } a && ids[second] is { } b)
            {
                db.RelatedTickets.Add(RelatedTicket.Create(a, b));
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<Guid> SeedTicketAsync(
        Guid organizationId,
        DemoTicket demo,
        Department department,
        Directory directory,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var openedAt = now.AddHours(-demo.AgeHours);
        var tags = await sql.GetOrCreateTagsAsync(organizationId, demo.Tags, cancellationToken);
        var category = directory.Category(department.Id, demo.Category);
        var ticket = Ticket.Create(
            new NewTicket(
                organizationId,
                directory.People[demo.Requester],
                department.Id,
                TeamId: null,
                AssigneeId: null,
                category?.Id,
                demo.Subject,
                demo.Description,
                demo.Priority,
                demo.DueInHours is { } hours ? now.AddHours(hours) : null,
                tags),
            directory.People[demo.Requester],
            openedAt);

        db.Tickets.Add(ticket);
        var updatedAt = openedAt;

        foreach (var step in demo.Steps)
        {
            var at = openedAt.AddHours(step.AfterHours);
            Apply(step, ticket, category?.Name, directory, at);
            updatedAt = step is Note ? updatedAt : at;
        }

        // Saved one by one, so that numbers follow the order in which the tickets were opened.
        await db.SaveChangesAsync(cancellationToken);
        await db.Tickets
            .Where(t => t.Id == ticket.Id)
            .ExecuteUpdateAsync(
                update => update.SetProperty(t => t.CreatedAt, openedAt).SetProperty(t => t.UpdatedAt, updatedAt),
                cancellationToken);

        // These events are invented history. Delivering them would notify people about it.
        var messages = db.ChangeTracker.Entries<OutboxMessage>().Select(e => e.Entity.Id).ToList();
        await db.OutboxMessages.Where(m => messages.Contains(m.Id)).ExecuteDeleteAsync(cancellationToken);
        db.ChangeTracker.Clear();
        return ticket.Id;
    }

    private void Apply(DemoStep step, Ticket ticket, string? category, Directory directory, DateTimeOffset at)
    {
        var actor = directory.People[step.By];

        switch (step)
        {
            case Reply reply:
                AddComment(ticket, actor, reply.Text, isInternal: false, at);
                break;
            case Note note:
                AddComment(ticket, actor, note.Text, isInternal: true, at);
                break;
            case Move move:
                ticket.ChangeStatus(move.To, actor, at);
                break;
            case Raise raise:
                ticket.Edit(
                    new TicketEdit(
                        ticket.Subject, ticket.Description, raise.To, ticket.CategoryId, category, ticket.DueAt, ticket.Tags),
                    category,
                    actor,
                    at);
                break;
            case Give give:
                var team = directory.Team(ticket.DepartmentId, give.Team);
                Guid? assignee = give.Assignee is null ? null : directory.People[give.Assignee];
                ticket.Place(
                    new TicketPlacement(ticket.DepartmentId, team?.Id, assignee),
                    directory.Names(ticket.DepartmentId, ticket.TeamId, ticket.AssigneeId, category),
                    directory.Names(ticket.DepartmentId, team?.Id, assignee, category),
                    actor,
                    at);
                break;
        }
    }

    private void AddComment(Ticket ticket, Guid authorId, string text, bool isInternal, DateTimeOffset at)
    {
        db.TicketComments.Add(TicketComment.Create(ticket.Id, authorId, text, isInternal, at));
        db.TicketHistory.Add(TicketHistoryEntry.Create(
            ticket.Id, authorId, TicketAction.CommentAdded, at, isInternal: isInternal));
    }

    /// <summary>Teams and categories may have been renamed since. What is not found is left empty.</summary>
    private sealed record Directory(
        List<Department> Departments,
        List<Team> Teams,
        List<TicketCategory> Categories,
        IReadOnlyDictionary<string, Guid> People,
        Dictionary<Guid, string> UserNames)
    {
        public Department? Department(string key) => Departments.Find(d => d.Key == key);

        public Team? Team(Guid? departmentId, string? name) =>
            Teams.Find(t => t.DepartmentId == departmentId && t.Name == name);

        public TicketCategory? Category(Guid departmentId, string name) =>
            Categories.Find(c => c.DepartmentId == departmentId && c.Name == name);

        public PlacementNames Names(Guid departmentId, Guid? teamId, Guid? assigneeId, string? category) => new(
            Departments.Single(d => d.Id == departmentId).Name,
            Teams.Find(t => t.Id == teamId)?.Name,
            assigneeId is { } id ? UserNames[id] : null,
            category);
    }
}
