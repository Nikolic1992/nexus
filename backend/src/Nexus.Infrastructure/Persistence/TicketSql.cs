using Microsoft.EntityFrameworkCore;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Infrastructure.Persistence.Configurations;
using NpgsqlTypes;

namespace Nexus.Infrastructure.Persistence;

internal sealed class TicketSql(NexusDbContext db) : ITicketSql
{
    public IQueryable<Ticket> Search(IQueryable<Ticket> tickets, string text)
    {
        var words = TextSearch.ToPrefixQuery(text);

        return TicketNumber.TryParse(text, out var number)
            ? tickets.Where(t => t.Number == number || EF.Property<NpgsqlTsVector>(t, TicketConfiguration.SearchVector)
                .Matches(EF.Functions.ToTsQuery(TextSearch.Language, words)))
            : tickets.Where(t => EF.Property<NpgsqlTsVector>(t, TicketConfiguration.SearchVector)
                .Matches(EF.Functions.ToTsQuery(TextSearch.Language, words)));
    }

    public async Task<IReadOnlyList<Tag>> GetOrCreateTagsAsync(
        Guid organizationId, IReadOnlyCollection<string> names, CancellationToken cancellationToken)
    {
        // Sorted, so that two requests creating the same tags wait for each other instead of deadlocking.
        var created = names.Order(StringComparer.Ordinal).Select(name => Tag.Create(organizationId, name)).ToList();
        var ids = created.Select(t => t.Id).ToArray();
        var texts = created.Select(t => t.Name).ToArray();

        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO nexus.tags (id, organization_id, name)
            SELECT id, {organizationId}, name FROM unnest({ids}, {texts}) AS new_tags (id, name)
            ON CONFLICT (organization_id, name) DO NOTHING
            """,
            cancellationToken);

        return await db.Tags
            .Where(t => t.OrganizationId == organizationId && texts.Contains(t.Name))
            .ToListAsync(cancellationToken);
    }
}
