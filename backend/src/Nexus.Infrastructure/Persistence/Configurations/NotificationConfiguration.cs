using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.Application.Identity;
using Nexus.Domain.Entities;

namespace Nexus.Infrastructure.Persistence.Configurations;

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("notifications");
        builder.Property(n => n.Id).ValueGeneratedNever();
        builder.HasEnumText(n => n.Kind, "kind");

        // A message can be delivered more than once. This is what makes a second notification impossible.
        builder.HasIndex(n => new { n.EventId, n.UserId }).IsUnique();
        builder.HasIndex(n => new { n.UserId, n.CreatedAt }).IsDescending(false, true);
        builder.HasIndex(n => new { n.UserId, n.CreatedAt }, "unread")
            .IsDescending(false, true).HasFilter("read_at IS NULL").HasDatabaseName("ix_notifications_unread");
        // For the clean-up.
        builder.HasIndex(n => n.CreatedAt);
        builder.HasIndex(n => n.TicketId);

        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Ticket>().WithMany().HasForeignKey(n => n.TicketId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<TicketHistoryEntry>().WithMany().HasForeignKey(n => n.EventId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class NotificationPreferenceConfiguration : IEntityTypeConfiguration<NotificationPreference>
{
    public void Configure(EntityTypeBuilder<NotificationPreference> builder)
    {
        builder.ToTable("notification_preferences");
        builder.HasKey(p => new { p.UserId, p.Channel, p.Kind });
        builder.HasEnumText(p => p.Kind, "kind");
        builder.HasEnumText(p => p.Channel, "channel");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class TicketMentionConfiguration : IEntityTypeConfiguration<TicketMention>
{
    public void Configure(EntityTypeBuilder<TicketMention> builder)
    {
        builder.ToTable("ticket_mentions");
        builder.HasKey(m => new { m.EventId, m.UserId });
        builder.HasIndex(m => m.UserId);
        builder.HasOne<TicketHistoryEntry>().WithMany().HasForeignKey(m => m.EventId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
