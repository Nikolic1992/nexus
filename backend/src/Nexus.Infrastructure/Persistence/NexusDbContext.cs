using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;

namespace Nexus.Infrastructure.Persistence;

public sealed class NexusDbContext(DbContextOptions<NexusDbContext> options)
    : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>(options), IApplicationDbContext
{
    /// <summary>
    /// Supabase publishes the "public" schema through its Data API. A private schema keeps every
    /// table reachable only through this application (ADR 0002).
    /// </summary>
    public const string Schema = "nexus";

    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public const string TicketNumberSequence = "ticket_numbers";

    public DbSet<Organization> Organizations => Set<Organization>();

    public DbSet<Department> Departments => Set<Department>();

    public DbSet<Team> Teams => Set<Team>();

    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<Ticket> Tickets => Set<Ticket>();

    public DbSet<TicketCategory> TicketCategories => Set<TicketCategory>();

    public DbSet<TicketComment> TicketComments => Set<TicketComment>();

    public DbSet<TicketAttachment> TicketAttachments => Set<TicketAttachment>();

    public DbSet<TicketHistoryEntry> TicketHistory => Set<TicketHistoryEntry>();

    public DbSet<TicketAssignment> TicketAssignments => Set<TicketAssignment>();

    public DbSet<TicketWatcher> TicketWatchers => Set<TicketWatcher>();

    public DbSet<RelatedTicket> RelatedTickets => Set<RelatedTicket>();

    public DbSet<Tag> Tags => Set<Tag>();

    public DbSet<SavedView> SavedViews => Set<SavedView>();

    public DbSet<Article> Articles => Set<Article>();

    public DbSet<BusinessHours> BusinessHours => Set<BusinessHours>();

    public DbSet<SlaPolicy> SlaPolicies => Set<SlaPolicy>();

    public DbSet<SlaTracking> SlaTracking => Set<SlaTracking>();

    public DbSet<WorkflowRule> WorkflowRules => Set<WorkflowRule>();

    public DbSet<WorkflowExecution> WorkflowExecutions => Set<WorkflowExecution>();

    public DbSet<AutomationEvent> AutomationEvents => Set<AutomationEvent>();

    public DbSet<TicketMention> TicketMentions => Set<TicketMention>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();

    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    public async IAsyncEnumerable<T> StreamAsync<T>(
        IQueryable<T> query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var rows = new StreamingStrategy(this).Start(query, cancellationToken);

        while (await rows.MoveNextAsync())
        {
            yield return rows.Current;
        }
    }

    public Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken) =>
        Database.CreateExecutionStrategy().ExecuteAsync(
            async ct =>
            {
                ChangeTracker.Clear();
                await using var transaction = await Database.BeginTransactionAsync(ct);
                var result = await operation(ct);
                await transaction.CommitAsync(ct);
                return result;
            },
            cancellationToken);

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema(Schema);
        builder.HasSequence<long>(TicketNumberSequence);

        builder.HasDbFunction(typeof(SqlFunctions).GetMethod(nameof(SqlFunctions.WidthBucket))!)
            .HasName("width_bucket")
            .IsBuiltIn();

        // External logins, two-factor tokens and per-user claims are not used. Permissions have their own
        // table, so role claims are not needed either.
        builder.Ignore<IdentityUserClaim<Guid>>();
        builder.Ignore<IdentityUserLogin<Guid>>();
        builder.Ignore<IdentityUserToken<Guid>>();
        builder.Ignore<IdentityRoleClaim<Guid>>();

        builder.ApplyConfigurationsFromAssembly(typeof(NexusDbContext).Assembly);
    }
}
