using Nexus.Domain.Common;

namespace Nexus.Domain.Entities;

public sealed class TicketAttachment : Entity, ITicketContent
{
    public const int FileNameMaxLength = 160;
    public const int StorageKeyMaxLength = 64;

    private TicketAttachment() { }

    public Guid TicketId { get; private set; }

    /// <summary>Set when the file was sent with a reply or note, whose visibility it then shares.</summary>
    public Guid? CommentId { get; private set; }

    public Guid UploadedById { get; private set; }

    /// <summary>The name shown to people. It plays no part in where the file is stored.</summary>
    public string FileName { get; private set; } = null!;

    /// <summary>Derived from the file's content by the server, not taken from the upload.</summary>
    public string ContentType { get; private set; } = null!;

    public long SizeBytes { get; private set; }

    public string StorageKey { get; private set; } = null!;

    public bool IsInternal { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static TicketAttachment Create(
        Guid ticketId,
        Guid? commentId,
        Guid uploadedById,
        string fileName,
        string contentType,
        long sizeBytes,
        string storageKey,
        bool isInternal,
        DateTimeOffset now) => new()
        {
            TicketId = ticketId,
            CommentId = commentId,
            UploadedById = uploadedById,
            FileName = Guard.Text(fileName, FileNameMaxLength, "attachment.invalid_name", "File name"),
            ContentType = contentType,
            SizeBytes = sizeBytes,
            StorageKey = storageKey,
            IsInternal = isInternal,
            CreatedAt = now,
        };
}
