using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Identity;
using Nexus.Domain.Entities;

namespace Nexus.Application.Interfaces;

/// <summary>
/// The persistence boundary for use cases. EF Core already provides a unit of work and composable
/// queries, so handlers use it directly instead of going through repositories (ADR 0001).
/// </summary>
public interface IApplicationDbContext
{
    DbSet<Organization> Organizations { get; }

    DbSet<Department> Departments { get; }

    DbSet<Team> Teams { get; }

    DbSet<TeamMember> TeamMembers { get; }

    DbSet<ApplicationUser> Users { get; }

    DbSet<IdentityUserRole<Guid>> UserRoles { get; }

    DbSet<RolePermission> RolePermissions { get; }

    DbSet<Ticket> Tickets { get; }

    DbSet<TicketCategory> TicketCategories { get; }

    DbSet<TicketComment> TicketComments { get; }

    DbSet<TicketAttachment> TicketAttachments { get; }

    DbSet<TicketHistoryEntry> TicketHistory { get; }

    DbSet<TicketAssignment> TicketAssignments { get; }

    DbSet<TicketWatcher> TicketWatchers { get; }

    DbSet<RelatedTicket> RelatedTickets { get; }

    DbSet<Tag> Tags { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Runs the operation in one transaction and repeats all of it after a transient failure. The change
    /// tracker is emptied before each attempt, so the operation must load every entity it changes.
    /// </summary>
    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken);
}
