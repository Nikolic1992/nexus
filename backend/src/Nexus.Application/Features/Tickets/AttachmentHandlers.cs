using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Nexus.Application.Common;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Tickets;

/// <param name="Content">Has to support seeking, because the format is checked before the file is stored.</param>
/// <param name="CommentId">The reply or note the file belongs to. It decides who sees the file.</param>
public sealed record AttachmentUpload(string? FileName, long Length, Stream Content, Guid? CommentId, bool IsInternal);

public sealed record AttachmentDownload(string FileName, string ContentType, Stream Content);

/// <summary>
/// Anyone who can reply to a ticket can also attach files to it. The tickets.update permission would keep
/// requesters from sending a screenshot of their own problem.
/// </summary>
public sealed partial class UploadAttachmentHandler(
    IApplicationDbContext db,
    IFileStorage storage,
    TicketViewerReader viewers,
    TimeProvider timeProvider,
    ILogger<UploadAttachmentHandler> logger)
{
    public const int MaxPerTicket = 50;

    private const string Field = "file";

    public async Task<TicketAttachmentItem> HandleAsync(
        Guid userId, Guid ticketId, AttachmentUpload upload, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var target = await db.FindTargetAsync(viewer, ticketId, cancellationToken);
        var isInternal = await IsInternalAsync(viewer, target, upload, cancellationToken);
        var (fileName, contentType) = Inspect(upload);

        if (await db.TicketAttachments.CountAsync(a => a.TicketId == ticketId, cancellationToken) >= MaxPerTicket)
        {
            throw new RequestValidationException(Field, $"A ticket can hold {MaxPerTicket} files.");
        }

        var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        upload.Content.Position = 0;

        try
        {
            await storage.SaveAsync(key, upload.Content, cancellationToken);
            return await RecordAsync(cancellationToken);
        }
        catch
        {
            // Without a row nobody can reach the file, so it must not stay behind.
            await DiscardAsync(key);
            throw;
        }

        Task<TicketAttachmentItem> RecordAsync(CancellationToken token) => db.ExecuteInTransactionAsync(
            async ct =>
            {
                var now = timeProvider.GetUtcNow();
                await db.TouchAsync(ticketId, isInternal, now, ct);

                var attachment = TicketAttachment.Create(
                    ticketId, upload.CommentId, userId, fileName, contentType, upload.Length, key, isInternal, now);
                db.TicketAttachments.Add(attachment);
                db.TicketHistory.Add(TicketHistoryEntry.Create(
                    ticketId, userId, TicketAction.AttachmentAdded, now,
                    [new TicketChange("attachment", null, fileName)], isInternal));
                await db.SaveChangesAsync(ct);

                return await db.TicketAttachments.Where(a => a.Id == attachment.Id).ToItems(db).SingleAsync(ct);
            },
            token);
    }

    private async Task<bool> IsInternalAsync(
        TicketViewer viewer, TicketTarget target, AttachmentUpload upload, CancellationToken cancellationToken)
    {
        if (upload.CommentId is not { } commentId)
        {
            return upload.IsInternal && !viewer.WorksIn(target.DepartmentId)
                ? throw new AccessDeniedException("Only the department that handles this ticket can add internal files.")
                : upload.IsInternal;
        }

        // Only the writer can add to a message, or a file could be made to look like somebody else sent it.
        return await db.TicketComments
            .VisibleTo(db.Tickets, viewer)
            .Where(c => c.Id == commentId && c.TicketId == target.Id && c.AuthorId == viewer.UserId)
            .Select(c => (bool?)c.IsInternal)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new RequestValidationException("commentId", "Files can be added only to a message you wrote.");
    }

    private static (string FileName, string ContentType) Inspect(AttachmentUpload upload)
    {
        if (upload.Length == 0)
        {
            throw new RequestValidationException(Field, "This file is empty.");
        }

        if (upload.Length > AttachmentInspector.MaxBytes)
        {
            throw new RequestValidationException(
                Field, $"Files can be up to {AttachmentInspector.MaxBytes / (1024 * 1024)} MB.");
        }

        return AttachmentInspector.CleanFileName(upload.FileName) is { } fileName
            && AttachmentInspector.FindContentType(fileName, upload.Content) is { } contentType
            ? (fileName, contentType)
            : throw new RequestValidationException(
                Field,
                $"This file cannot be attached. Its content has to match one of these formats: {AttachmentInspector.AllowedExtensions}.");
    }

    private async Task DiscardAsync(string key)
    {
        try
        {
            await storage.DeleteAsync(key, CancellationToken.None);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogOrphan(logger, exception, key);
        }
    }

    [LoggerMessage(LogLevel.Warning, "The file {StorageKey} of a failed upload could not be removed")]
    private static partial void LogOrphan(ILogger logger, Exception exception, string storageKey);
}

public sealed partial class DownloadAttachmentHandler(
    IApplicationDbContext db, IFileStorage storage, TicketViewerReader viewers, ILogger<DownloadAttachmentHandler> logger)
{
    public async Task<AttachmentDownload> HandleAsync(Guid userId, Guid attachmentId, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var attachment = await db.TicketAttachments
            .AsNoTracking()
            .VisibleTo(db.Tickets, viewer)
            .SingleOrDefaultAsync(a => a.Id == attachmentId, cancellationToken)
            ?? throw new NotFoundException();

        var content = await storage.OpenReadAsync(attachment.StorageKey, cancellationToken);

        if (content is null)
        {
            LogMissing(logger, attachment.Id, attachment.StorageKey);
            throw new NotFoundException();
        }

        return new AttachmentDownload(attachment.FileName, attachment.ContentType, content);
    }

    [LoggerMessage(LogLevel.Error, "Attachment {AttachmentId} has no file {StorageKey} in storage")]
    private static partial void LogMissing(ILogger logger, Guid attachmentId, string storageKey);
}
