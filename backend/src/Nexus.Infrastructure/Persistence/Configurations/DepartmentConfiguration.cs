using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.Domain.Entities;

namespace Nexus.Infrastructure.Persistence.Configurations;

internal sealed class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> builder)
    {
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.Key).HasMaxLength(Department.KeyMaxLength);
        builder.Property(d => d.Name).HasMaxLength(Department.NameMaxLength);
        builder.Property(d => d.Version).IsConcurrencyToken();
        builder.Property(d => d.Description).HasMaxLength(Department.DescriptionMaxLength);

        // These also serve lookups by organisation, so the foreign key needs no index of its own.
        builder.HasIndex(d => new { d.OrganizationId, d.Key }).IsUnique();
        builder.HasIndex(d => new { d.OrganizationId, d.Name }).IsUnique();

        builder.HasOne<Organization>()
            .WithMany()
            .HasForeignKey(d => d.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
