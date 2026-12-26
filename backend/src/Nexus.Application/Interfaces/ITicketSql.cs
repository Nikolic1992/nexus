using Nexus.Domain.Entities;

namespace Nexus.Application.Interfaces;

/// <summary>The few ticket statements that need PostgreSQL features LINQ cannot express.</summary>
public interface ITicketSql
{
    /// <summary>
    /// Keeps tickets whose subject or description contains every word, or a word starting with it. Notes
    /// and replies are not searched, so a result can never reveal that a note mentions something.
    /// </summary>
    IQueryable<Ticket> Search(IQueryable<Ticket> tickets, string text);

    /// <summary>Returns the tags with these normalised names and creates the missing ones. Safe in parallel.</summary>
    Task<IReadOnlyList<Tag>> GetOrCreateTagsAsync(
        Guid organizationId, IReadOnlyCollection<string> names, CancellationToken cancellationToken);
}
