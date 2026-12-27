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

    DbSet<ApplicationRole> Roles { get; }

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

    DbSet<SavedView> SavedViews { get; }

    DbSet<Article> Articles { get; }

    DbSet<BusinessHours> BusinessHours { get; }

    DbSet<SlaPolicy> SlaPolicies { get; }

    DbSet<SlaTracking> SlaTracking { get; }

    DbSet<WorkflowRule> WorkflowRules { get; }

    DbSet<WorkflowExecution> WorkflowExecutions { get; }

    DbSet<AutomationEvent> AutomationEvents { get; }

    DbSet<TicketMention> TicketMentions { get; }

    DbSet<Notification> Notifications { get; }

    DbSet<NotificationPreference> NotificationPreferences { get; }

    /// <summary>Only ever added to. The database refuses anything else.</summary>
    DbSet<AuditEntry> AuditLog { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Runs the operation in one transaction and repeats all of it after a transient failure. The change
    /// tracker is emptied before each attempt, so the operation must load every entity it changes.
    /// </summary>
    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken);

    /// <summary>
    /// Reads a result of any size row by row. An ordinary query holds its complete result in memory first,
    /// so that it can be repeated after a transient failure. This one is not repeated: a failure half way
    /// reaches the caller.
    /// </summary>
    IAsyncEnumerable<T> StreamAsync<T>(IQueryable<T> query, CancellationToken cancellationToken);
}
