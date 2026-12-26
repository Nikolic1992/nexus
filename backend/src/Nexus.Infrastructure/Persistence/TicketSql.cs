using System.Text;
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
        var words = ToPrefixQuery(text);

        return TicketNumber.TryParse(text, out var number)
            ? tickets.Where(t => t.Number == number || EF.Property<NpgsqlTsVector>(t, TicketConfiguration.SearchVector)
                .Matches(EF.Functions.ToTsQuery(TicketConfiguration.SearchLanguage, words)))
            : tickets.Where(t => EF.Property<NpgsqlTsVector>(t, TicketConfiguration.SearchVector)
                .Matches(EF.Functions.ToTsQuery(TicketConfiguration.SearchLanguage, words)));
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

    /// <summary>
    /// Turns "vpn 10.4" into "'vpn':* &amp; '10.4':*". Quoting makes PostgreSQL split each part exactly as it
    /// split the stored text, and leaves nothing of the user's input to be read as an operator.
    /// </summary>
    internal static string ToPrefixQuery(string text)
    {
        var query = new StringBuilder();

#pragma warning disable CA1308 // Lower case is what the search column holds.
        foreach (var word in text.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var quoted = word.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "''", StringComparison.Ordinal);
            query.Append(query.Length == 0 ? "" : " & ").Append('\'').Append(quoted).Append("':*");
        }
#pragma warning restore CA1308

        return query.ToString();
    }
}
