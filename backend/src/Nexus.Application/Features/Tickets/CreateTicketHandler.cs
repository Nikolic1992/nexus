using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Sla;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;

namespace Nexus.Application.Features.Tickets;

public sealed class CreateTicketHandler(
    IApplicationDbContext db,
    IIdempotentExecutor idempotency,
    TicketViewerReader viewers,
    TicketReferences references,
    TicketReader reader,
    SlaTracker sla,
    TimeProvider timeProvider)
{
    public async Task<TicketDetail> HandleAsync(
        Guid userId, CreateTicketRequest request, string? idempotencyKey, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        return await idempotency.ExecuteAsync(
            new IdempotentRequest(userId, idempotencyKey, "tickets.create", request),
            async ct =>
            {
                var now = timeProvider.GetUtcNow();
                var ticket = await BuildAsync(viewer, request, now, ct);
                db.Tickets.Add(ticket);
                await sla.FollowAsync(ticket, now, ct);
                await db.SaveChangesAsync(ct);
                return await reader.FindAsync(viewer, ticket.Id, ct)
                    ?? throw new InvalidOperationException("A new ticket is not visible to the person who created it.");
            },
            cancellationToken);
    }

    private async Task<Ticket> BuildAsync(
        TicketViewer viewer, CreateTicketRequest request, DateTimeOffset now, CancellationToken cancellationToken)
    {
        RefuseTriage(viewer, request);

        var (placement, _) = await references.ResolvePlacementAsync(
            viewer.OrganizationId, request.DepartmentId, request.TeamId, request.AssigneeId, cancellationToken);
        await references.ResolveCategoryAsync(request.DepartmentId, request.CategoryId, cancellationToken);

        return Ticket.Create(
            new NewTicket(
                viewer.OrganizationId,
                await ResolveRequesterAsync(viewer, request.RequesterId, cancellationToken),
                placement.DepartmentId,
                placement.TeamId,
                placement.AssigneeId,
                request.CategoryId,
                request.Subject,
                request.Description,
                request.Priority,
                references.ResolveDueDate(request.DueAt),
                await references.ResolveTagsAsync(viewer.OrganizationId, request.Tags, cancellationToken)),
            viewer.UserId,
            now);
    }

    /// <summary>
    /// Whoever asks describes the problem; the department that receives it decides who works on it and by
    /// when. Refused rather than ignored, so that nobody believes a due date was accepted.
    /// </summary>
    private static void RefuseTriage(TicketViewer viewer, CreateTicketRequest request)
    {
        const string message = "Only the department that handles the ticket can set this.";
        var mayAssign = viewer.May(Permissions.TicketsAssign, request.DepartmentId);
        var mayUpdate = viewer.May(Permissions.TicketsUpdate, request.DepartmentId);

        var refused = request switch
        {
            { TeamId: not null } when !mayAssign => "teamId",
            { AssigneeId: not null } when !mayAssign => "assigneeId",
            { RequesterId: { } id } when !mayUpdate && id != viewer.UserId => "requesterId",
            { DueAt: not null } when !mayUpdate => "dueAt",
            { Tags.Count: > 0 } when !mayUpdate => "tags",
            _ => null,
        };

        if (refused is not null)
        {
            throw new RequestValidationException(refused, message);
        }
    }

    private async Task<Guid> ResolveRequesterAsync(TicketViewer viewer, Guid? requesterId, CancellationToken cancellationToken)
    {
        if (requesterId is not { } id || id == viewer.UserId)
        {
            return viewer.UserId;
        }

        return await db.Users.AnyAsync(u => u.Id == id && u.OrganizationId == viewer.OrganizationId && u.IsActive, cancellationToken)
            ? id
            : throw new RequestValidationException("requesterId", "Choose a person from the list.");
    }
}
