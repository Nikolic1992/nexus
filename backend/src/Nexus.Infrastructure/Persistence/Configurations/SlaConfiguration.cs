using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.Application.Identity;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;
using Nexus.Domain.Sla;

namespace Nexus.Infrastructure.Persistence.Configurations;

internal sealed class BusinessHoursConfiguration : IEntityTypeConfiguration<BusinessHours>
{
    public void Configure(EntityTypeBuilder<BusinessHours> builder)
    {
        builder.ToTable("business_hours");
        builder.Property(h => h.Id).ValueGeneratedNever();
        builder.Property(h => h.Name).HasMaxLength(BusinessHours.NameMaxLength);
        builder.Property(h => h.Periods).HasJsonText<IReadOnlyList<WorkingPeriod>, List<WorkingPeriod>>();
        builder.Property(h => h.Version).IsConcurrencyToken();
        builder.HasIndex(h => new { h.OrganizationId, h.Name }).IsUnique();
        builder.HasOne<Organization>().WithMany().HasForeignKey(h => h.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(h => h.Holidays).WithOne().HasForeignKey(h => h.BusinessHoursId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class BusinessHolidayConfiguration : IEntityTypeConfiguration<BusinessHoliday>
{
    public void Configure(EntityTypeBuilder<BusinessHoliday> builder)
    {
        builder.ToTable("business_holidays");
        builder.Property(h => h.Id).ValueGeneratedNever();
        builder.Property(h => h.Name).HasMaxLength(BusinessHoliday.NameMaxLength);
        builder.HasIndex(h => new { h.BusinessHoursId, h.Date }).IsUnique();
    }
}

internal sealed class SlaPolicyConfiguration : IEntityTypeConfiguration<SlaPolicy>
{
    public void Configure(EntityTypeBuilder<SlaPolicy> builder)
    {
        builder.ToTable("sla_policies");
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Name).HasMaxLength(SlaPolicy.NameMaxLength);
        builder.Property(p => p.Version).IsConcurrencyToken();
        builder.HasIndex(p => new { p.OrganizationId, p.Name }).IsUnique();
        // One policy for each department, and one without a department.
        builder.HasIndex(p => new { p.OrganizationId, p.DepartmentId }).IsUnique().AreNullsDistinct(false);
        builder.HasOne<Organization>().WithMany().HasForeignKey(p => p.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(p => p.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BusinessHours>().WithMany().HasForeignKey(p => p.BusinessHoursId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(p => p.Targets).WithOne().HasForeignKey(t => t.PolicyId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(p => p.Escalations).WithOne().HasForeignKey(e => e.PolicyId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SlaTargetConfiguration : IEntityTypeConfiguration<SlaTarget>
{
    public void Configure(EntityTypeBuilder<SlaTarget> builder)
    {
        builder.ToTable("sla_targets");
        builder.HasKey(t => new { t.PolicyId, t.Priority });
        builder.HasEnumText(t => t.Priority, "priority");
    }
}

internal sealed class EscalationRuleConfiguration : IEntityTypeConfiguration<EscalationRule>
{
    public void Configure(EntityTypeBuilder<EscalationRule> builder)
    {
        builder.ToTable("escalation_rules");
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.HasEnumText(e => e.Kind, "kind");
        builder.HasEnumText(e => e.Trigger, "trigger");
        builder.HasOptionalEnumText(e => e.Priority, "priority");
        builder.HasOne<Team>().WithMany().HasForeignKey(e => e.TeamId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SlaTrackingConfiguration : IEntityTypeConfiguration<SlaTracking>
{
    public void Configure(EntityTypeBuilder<SlaTracking> builder)
    {
        builder.ToTable("sla_tracking");
        builder.HasKey(t => new { t.TicketId, t.Kind });
        builder.HasEnumText(t => t.Kind, "kind");
        builder.HasOne<Ticket>().WithMany().HasForeignKey(t => t.TicketId).OnDelete(DeleteBehavior.Cascade);
        // Finished tickets do not keep hours from being deleted. Nothing is measured for them any more.
        builder.HasOne<BusinessHours>().WithMany().HasForeignKey(t => t.BusinessHoursId).OnDelete(DeleteBehavior.SetNull);

        // What the background job looks for, and nothing else: rows leave these once they are dealt with.
        builder.HasIndex(t => t.DueAt).HasDatabaseName("ix_sla_tracking_due")
            .HasFilter("completed_at IS NULL AND breached_at IS NULL AND due_at IS NOT NULL");
        builder.HasIndex(t => t.WarnAt).HasDatabaseName("ix_sla_tracking_warn")
            .HasFilter("completed_at IS NULL AND breached_at IS NULL AND warned_at IS NULL AND warn_at IS NOT NULL");
        // How the open tickets stand: a few thousand rows, while the finished ones only ever grow in number.
        builder.HasIndex(t => new { t.TicketId, t.DueAt }).HasDatabaseName("ix_sla_tracking_open")
            .HasFilter("completed_at IS NULL");
    }
}

internal sealed class WorkflowRuleConfiguration : IEntityTypeConfiguration<WorkflowRule>
{
    public void Configure(EntityTypeBuilder<WorkflowRule> builder)
    {
        builder.ToTable("workflow_rules");
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Name).HasMaxLength(WorkflowRule.NameMaxLength);
        builder.Property(r => r.Priorities).HasJsonText<IReadOnlyList<TicketPriority>, List<TicketPriority>>();
        builder.HasOptionalEnumText(r => r.SetPriority, "set_priority");
        builder.Property(r => r.Version).IsConcurrencyToken();
        builder.HasIndex(r => new { r.OrganizationId, r.Name }).IsUnique();
        builder.HasOne<Organization>().WithMany().HasForeignKey(r => r.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(r => r.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TicketCategory>().WithMany().HasForeignKey(r => r.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Team>().WithMany().HasForeignKey(r => r.TeamId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.AssigneeId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class WorkflowExecutionConfiguration : IEntityTypeConfiguration<WorkflowExecution>
{
    public void Configure(EntityTypeBuilder<WorkflowExecution> builder)
    {
        builder.ToTable("workflow_executions");
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.HasEnumText(e => e.Outcome, "outcome");
        builder.Property(e => e.Detail).HasMaxLength(WorkflowExecution.DetailMaxLength);
        // The event is gone by the time anyone reads this, so there is no foreign key to it.
        builder.HasIndex(e => new { e.EventId, e.RuleId }).IsUnique();
        builder.HasIndex(e => new { e.RuleId, e.OccurredAt });
        builder.HasIndex(e => e.TicketId);
        builder.HasOne<WorkflowRule>().WithMany().HasForeignKey(e => e.RuleId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Ticket>().WithMany().HasForeignKey(e => e.TicketId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class AutomationEventConfiguration : IEntityTypeConfiguration<AutomationEvent>
{
    public void Configure(EntityTypeBuilder<AutomationEvent> builder)
    {
        builder.ToTable("automation_events");
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.HasEnumText(e => e.Kind, "kind");
        builder.HasOptionalEnumText(e => e.Target, "target");
        builder.Property(e => e.Before).HasJsonText<RuleFacts?, RuleFacts>();
        builder.Property(e => e.After).HasJsonText<RuleFacts?, RuleFacts>();
        builder.Property(e => e.LastError).HasMaxLength(QueuedWork.LastErrorMaxLength);
        builder.HasIndex(e => e.NextAttemptAt).HasFilter("failed_at IS NULL");
        builder.HasOne<Ticket>().WithMany().HasForeignKey(e => e.TicketId).OnDelete(DeleteBehavior.Cascade);
    }
}
