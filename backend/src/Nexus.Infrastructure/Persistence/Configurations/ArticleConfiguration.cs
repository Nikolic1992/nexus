using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.Application.Identity;
using Nexus.Domain.Entities;
using NpgsqlTypes;

namespace Nexus.Infrastructure.Persistence.Configurations;

internal sealed class ArticleConfiguration : IEntityTypeConfiguration<Article>
{
    public const string SearchVector = "SearchVector";

    public void Configure(EntityTypeBuilder<Article> builder)
    {
        builder.ToTable("articles", table =>
        {
            table.HasCheckConstraint("ck_articles_category", "category_id IS NULL OR department_id IS NOT NULL");
            table.HasCheckConstraint("ck_articles_published_at", "(state = 'Published') = (published_at IS NOT NULL)");
        });
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Title).HasMaxLength(Article.TitleMaxLength);
        builder.Property(a => a.Body).HasMaxLength(Article.BodyMaxLength);
        builder.HasEnumText(a => a.State, "state");
        builder.Property(a => a.Version).IsConcurrencyToken();
        // Words of the title have the weight A. They count for more, and suggestions look at nothing else.
        builder.Property<NpgsqlTsVector>(SearchVector)
            .HasComputedColumnSql($"setweight({TextSearch.VectorOf("title")}, 'A') || {TextSearch.VectorOf("body")}", stored: true);

        builder.HasOne<Organization>().WithMany().HasForeignKey(a => a.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(a => a.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TicketCategory>().WithMany().HasForeignKey(a => a.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(a => a.AuthorId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => new { a.OrganizationId, a.UpdatedAt }).IsDescending(false, true);
        builder.HasIndex(SearchVector).HasMethod("gin");
    }
}
