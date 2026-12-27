using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Notifications;

/// <param name="Actor">Null for what NEXUS did by itself.</param>
/// <param name="Changes">
/// The priority or status before and after, or the SLA target and its deadline. What somebody wrote is not
/// part of it.
/// </param>
/// <param name="CreatedAt">When it arrived. Send the newest one shown to mark everything up to it as read.</param>
public sealed record NotificationItem(
    Guid Id,
    NotificationKind Kind,
    NotificationTicket Ticket,
    PersonReference? Actor,
    IReadOnlyList<TicketChange> Changes,
    bool IsRead,
    DateTimeOffset CreatedAt);

public sealed record NotificationTicket(Guid Id, string Number, string Subject);

/// <summary>Newest first.</summary>
public sealed record NotificationQuery : IPagedQuery
{
    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 25;

    /// <summary>Only what has not been read.</summary>
    public bool Unread { get; init; }
}

internal sealed class NotificationQueryValidator : AbstractValidator<NotificationQuery>
{
    public NotificationQueryValidator() => this.Paged();
}

/// <param name="Count">Never more than <see cref="NotificationHandler.MaxCount"/>.</param>
/// <param name="IsMore">There are more than that.</param>
public sealed record UnreadCount(int Count, bool IsMore);

/// <param name="Through">Later ones stay unread, because the caller has not seen them yet.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MarkAllReadRequest(DateTimeOffset Through);

public sealed record NotificationPreferenceItem(NotificationKind Kind, bool IsEnabled);

/// <param name="Disabled">Everything the caller does not want to hear about. The rest is on.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NotificationPreferencesRequest(IReadOnlyList<NotificationKind> Disabled);

internal sealed class NotificationPreferencesRequestValidator : AbstractValidator<NotificationPreferencesRequest>
{
    public NotificationPreferencesRequestValidator() => RuleFor(r => r.Disabled)
        .Must(kinds => kinds is not null && kinds.All(Enum.IsDefined)).WithMessage("Unknown kind of notification.");
}

/// <summary>
/// What the caller has been told. Every query looks at the ticket behind a notification with the caller's
/// eyes of this moment. One about a ticket that they can no longer see is neither shown nor counted.
/// </summary>
public sealed class NotificationHandler(
    IApplicationDbContext db, IAdministrationSql locks, TicketViewerReader viewers, TimeProvider timeProvider)
{
    /// <summary>Counting stops here. Nobody needs the exact number, and the request is made every minute.</summary>
    public const int MaxCount = 99;

    private static readonly string[] ShownChanges = ["priority", "status", "target", "deadline"];

    public async Task<PagedResult<NotificationItem>> ListAsync(
        Guid userId, NotificationQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var visible = VisibleTo(viewer);

        if (query.Unread)
        {
            visible = visible.Where(n => n.ReadAt == null);
        }

        var page = await (
            from notification in visible
            join ticket in db.Tickets on notification.TicketId equals ticket.Id
            join cause in db.TicketHistory on notification.EventId equals cause.Id
            from actor in db.Users.Where(u => u.Id == cause.ActorId).DefaultIfEmpty()
            orderby notification.CreatedAt descending, notification.Id descending
            select new
            {
                notification.Id,
                notification.Kind,
                TicketId = ticket.Id,
                ticket.Number,
                ticket.Subject,
                Actor = actor == null ? null : new PersonReference(actor.Id, actor.DisplayName),
                cause.Changes,
                IsRead = notification.ReadAt != null,
                notification.CreatedAt,
            })
            .AsNoTracking()
            .TakePage(query)
            .ToListAsync(cancellationToken);

        return new PagedResult<NotificationItem>(
            [.. page.Select(n => new NotificationItem(
                n.Id,
                n.Kind,
                new NotificationTicket(n.TicketId, TicketNumber.Format(n.Number), n.Subject),
                n.Actor,
                [.. n.Changes.Where(c => ShownChanges.Contains(c.Field))],
                n.IsRead,
                n.CreatedAt))],
            query.Page,
            query.PageSize,
            await visible.CountAsync(cancellationToken));
    }

    public async Task<UnreadCount> CountUnreadAsync(Guid userId, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var count = await VisibleTo(viewer).Where(n => n.ReadAt == null)
            .OrderByDescending(n => n.CreatedAt).Take(MaxCount + 1).CountAsync(cancellationToken);
        return new UnreadCount(Math.Min(count, MaxCount), count > MaxCount);
    }

    /// <summary>Reading something twice is no mistake.</summary>
    public async Task MarkReadAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        DateTimeOffset? now = timeProvider.GetUtcNow();
        var updated = await VisibleTo(viewer)
            .Where(n => n.Id == id)
            .ExecuteUpdateAsync(update => update.SetProperty(n => n.ReadAt, n => n.ReadAt ?? now), cancellationToken);

        if (updated == 0)
        {
            throw new NotFoundException();
        }
    }

    public async Task MarkAllReadAsync(Guid userId, MarkAllReadRequest request, CancellationToken cancellationToken)
    {
        DateTimeOffset? now = timeProvider.GetUtcNow();
        var through = request.Through.ToUniversalTime();
        await db.Notifications
            .Where(n => n.UserId == userId && n.ReadAt == null && n.CreatedAt <= through)
            .ExecuteUpdateAsync(update => update.SetProperty(n => n.ReadAt, now), cancellationToken);
    }

    /// <summary>Every kind that can reach the caller, whether or not it is switched on.</summary>
    public async Task<IReadOnlyList<NotificationPreferenceItem>> GetPreferencesAsync(
        Guid userId, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var disabled = await db.NotificationPreferences
            .Where(p => p.UserId == userId && p.Channel == NotificationChannel.InApp && !p.IsEnabled)
            .Select(p => p.Kind)
            .ToListAsync(cancellationToken);

        return [.. KindsFor(viewer).Select(kind => new NotificationPreferenceItem(kind, !disabled.Contains(kind)))];
    }

    public async Task<IReadOnlyList<NotificationPreferenceItem>> SavePreferencesAsync(
        Guid userId, NotificationPreferencesRequest request, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var shown = KindsFor(viewer);
        var disabled = request.Disabled.Distinct().Intersect(shown).ToList();

        await db.ExecuteInTransactionAsync(
            async ct =>
            {
                // Two tabs that save at once would otherwise both add the same row.
                await locks.LockUsersAsync([userId], ct);
                // Kinds that the form does not show stay as they are, for the day their owner works in a team again.
                await db.NotificationPreferences
                    .Where(p => p.UserId == userId && p.Channel == NotificationChannel.InApp && shown.Contains(p.Kind))
                    .ExecuteDeleteAsync(ct);
                db.NotificationPreferences.AddRange(disabled.Select(kind =>
                    NotificationPreference.Create(userId, kind, NotificationChannel.InApp, isEnabled: false)));
                return await db.SaveChangesAsync(ct);
            },
            cancellationToken);

        return await GetPreferencesAsync(userId, cancellationToken);
    }

    private static NotificationKind[] KindsFor(TicketViewer viewer) =>
        viewer.SeesWholeOrganization || viewer.DepartmentIds.Count > 0
            ? Enum.GetValues<NotificationKind>()
            : [NotificationKind.PriorityChanged, NotificationKind.Commented, NotificationKind.Resolved];

    private IQueryable<Notification> VisibleTo(TicketViewer viewer) =>
        viewer.May(Permissions.TicketsRead)
            ? db.Notifications.Where(n => n.UserId == viewer.UserId).VisibleTo(db.Tickets, viewer)
            : db.Notifications.Where(_ => false);
}
