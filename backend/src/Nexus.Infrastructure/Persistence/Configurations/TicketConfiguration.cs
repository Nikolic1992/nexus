using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.Application.Identity;
using Nexus.Domain.Entities;
using NpgsqlTypes;

namespace Nexus.Infrastructure.Persistence.Configurations;

internal sealed class TicketConfiguration : IEntityTypeConfiguration<Ticket>
{
    /// <summary>
    /// The "simple" configuration does not reduce words to a stem, because requests arrive in more than one
    /// language. Search matches the beginning of a word instead.
    /// </summary>
    public const string SearchLanguage = "simple";

    public const string SearchVector = "SearchVector";

    private const string NotDeleted = "deleted_at IS NULL";

    public void Configure(EntityTypeBuilder<Ticket> builder)
    {
        builder.ToTable("tickets");
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Number)
            .HasDefaultValueSql($"nextval('{NexusDbContext.Schema}.{NexusDbContext.TicketNumberSequence}')");
        builder.Property(t => t.Subject).HasMaxLength(Ticket.SubjectMaxLength);
        builder.Property(t => t.Description).HasMaxLength(Ticket.DescriptionMaxLength);
        builder.HasEnumText(t => t.Status, "status");
        builder.HasEnumText(t => t.Priority, "priority");
        builder.Property(t => t.Version).IsConcurrencyToken();
        builder.Property<NpgsqlTsVector>(SearchVector)
            // Lower case by Unicode rules: text search itself follows the server's locale, and one that knows
            // only ASCII would keep "Štampač" and "štampač" apart.
            .HasComputedColumnSql(
                $"to_tsvector('{SearchLanguage}', lower((subject || ' ' || description) COLLATE \"und-x-icu\"))", stored: true);

        builder.HasOne<Organization>().WithMany().HasForeignKey(t => t.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(t => t.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Team>().WithMany().HasForeignKey(t => t.TeamId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TicketCategory>().WithMany().HasForeignKey(t => t.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(t => t.RequesterId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(t => t.AssigneeId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(t => t.History).WithOne().HasForeignKey(h => h.TicketId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(t => t.Assignments).WithOne().HasForeignKey(a => a.TicketId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(t => t.Tags).WithMany().UsingEntity<Dictionary<string, object>>(
            "ticket_tags",
            link => link.HasOne<Tag>().WithMany().HasForeignKey("tag_id").OnDelete(DeleteBehavior.Restrict),
            link => link.HasOne<Ticket>().WithMany().HasForeignKey("ticket_id").OnDelete(DeleteBehavior.Cascade),
            link => link.HasKey("ticket_id", "tag_id"));

        builder.HasIndex(t => t.Number).IsUnique();
        builder.HasIndex(t => new { t.OrganizationId, t.DepartmentId, t.Status, t.CreatedAt })
            .IsDescending(false, false, false, true).HasFilter(NotDeleted);
        builder.HasIndex(t => new { t.OrganizationId, t.UpdatedAt }).IsDescending(false, true).HasFilter(NotDeleted);
        builder.HasIndex(t => new { t.RequesterId, t.UpdatedAt }).IsDescending(false, true).HasFilter(NotDeleted);
        builder.HasIndex(t => new { t.AssigneeId, t.Status }).HasFilter(NotDeleted);
        // What is still open: queues, overdue tickets and the dashboard. It stays small while the table grows.
        builder.HasIndex(t => new { t.DepartmentId, t.TeamId })
            .HasDatabaseName("ix_tickets_open")
            .HasFilter($"{NotDeleted} AND status NOT IN ('Resolved', 'Closed')");
        builder.HasIndex(SearchVector).HasMethod("gin");
    }
}

internal sealed class TicketCommentConfiguration : IEntityTypeConfiguration<TicketComment>
{
    public void Configure(EntityTypeBuilder<TicketComment> builder)
    {
        builder.ToTable("ticket_comments");
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Body).HasMaxLength(TicketComment.BodyMaxLength);
        builder.HasIndex(c => new { c.TicketId, c.CreatedAt });
        builder.HasOne<Ticket>().WithMany().HasForeignKey(c => c.TicketId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(c => c.AuthorId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TicketAttachmentConfiguration : IEntityTypeConfiguration<TicketAttachment>
{
    public void Configure(EntityTypeBuilder<TicketAttachment> builder)
    {
        builder.ToTable("ticket_attachments");
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.FileName).HasMaxLength(TicketAttachment.FileNameMaxLength);
        builder.Property(a => a.ContentType).HasMaxLength(100);
        builder.Property(a => a.StorageKey).HasMaxLength(TicketAttachment.StorageKeyMaxLength);
        builder.HasIndex(a => a.TicketId);
        builder.HasIndex(a => a.StorageKey).IsUnique();
        builder.HasOne<Ticket>().WithMany().HasForeignKey(a => a.TicketId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TicketComment>().WithMany().HasForeignKey(a => a.CommentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(a => a.UploadedById).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TicketHistoryConfiguration : IEntityTypeConfiguration<TicketHistoryEntry>
{
    public void Configure(EntityTypeBuilder<TicketHistoryEntry> builder)
    {
        builder.ToTable("ticket_history");
        builder.Property(h => h.Id).ValueGeneratedNever();
        builder.HasEnumText(h => h.Action, "action");
        builder.Property(h => h.Changes)
            .HasColumnType("jsonb")
            .HasConversion(
                changes => JsonSerializer.Serialize(changes, JsonSerializerOptions.Web),
                json => JsonSerializer.Deserialize<List<TicketChange>>(json, JsonSerializerOptions.Web)!,
                // Entries are never edited, so comparing the reference is enough.
                new ValueComparer<IReadOnlyList<TicketChange>>(
                    (a, b) => ReferenceEquals(a, b), changes => changes.Count, changes => changes));
        builder.HasIndex(h => new { h.TicketId, h.OccurredAt });
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(h => h.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TicketAssignmentConfiguration : IEntityTypeConfiguration<TicketAssignment>
{
    public void Configure(EntityTypeBuilder<TicketAssignment> builder)
    {
        builder.ToTable("ticket_assignments");
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.HasIndex(a => new { a.AssigneeId, a.StartedAt });
        builder.HasIndex(a => a.TicketId);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(a => a.AssigneeId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TicketWatcherConfiguration : IEntityTypeConfiguration<TicketWatcher>
{
    public void Configure(EntityTypeBuilder<TicketWatcher> builder)
    {
        builder.ToTable("ticket_watchers");
        builder.HasKey(w => new { w.TicketId, w.UserId });
        builder.HasIndex(w => w.UserId);
        builder.HasOne<Ticket>().WithMany().HasForeignKey(w => w.TicketId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(w => w.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class RelatedTicketConfiguration : IEntityTypeConfiguration<RelatedTicket>
{
    public void Configure(EntityTypeBuilder<RelatedTicket> builder)
    {
        // The order keeps each pair to one row and rules out a link from a ticket to itself.
        builder.ToTable("related_tickets", table =>
            table.HasCheckConstraint("ck_related_tickets_order", "ticket_id < related_ticket_id"));
        builder.HasKey(r => new { r.TicketId, r.RelatedTicketId });
        builder.HasIndex(r => r.RelatedTicketId);
        builder.HasOne<Ticket>().WithMany().HasForeignKey(r => r.TicketId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Ticket>().WithMany().HasForeignKey(r => r.RelatedTicketId).OnDelete(DeleteBehavior.Cascade);
    }
}
