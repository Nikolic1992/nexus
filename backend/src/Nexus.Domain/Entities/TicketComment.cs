using Nexus.Domain.Common;

namespace Nexus.Domain.Entities;

/// <summary>A public reply, or a note that only staff can read. Plain text; it is never interpreted as HTML.</summary>
public sealed class TicketComment : Entity, ITicketContent
{
    public const int BodyMaxLength = 20_000;

    private TicketComment() { }

    public Guid TicketId { get; private set; }

    public Guid AuthorId { get; private set; }

    public string Body { get; private set; } = null!;

    public bool IsInternal { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static TicketComment Create(Guid ticketId, Guid authorId, string body, bool isInternal, DateTimeOffset now) => new()
    {
        TicketId = ticketId,
        AuthorId = authorId,
        Body = Guard.Text(body, BodyMaxLength, "comment.invalid_body", "Message"),
        IsInternal = isInternal,
        CreatedAt = now,
    };
}
