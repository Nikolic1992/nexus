using Nexus.Application.Common;
using Nexus.Application.Features.Sla;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Tickets;

public sealed class UpdateTicketHandler(
    IApplicationDbContext db,
    TicketViewerReader viewers,
    TicketReferences references,
    TicketReader reader,
    SlaTracker sla,
    TimeProvider timeProvider)
{
    public async Task<TicketDetail> HandleAsync(
        Guid userId, Guid ticketId, UpdateTicketRequest request, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        await db.ExecuteInTransactionAsync(
            async ct =>
            {
                var ticket = await db.LoadForChangeAsync(viewer, ticketId, ct);
                viewer.Demand(Permissions.TicketsUpdate, ticket.DepartmentId);
                ticket.EnsureVersion(request.Version);

                var now = timeProvider.GetUtcNow();
                var priority = ticket.Priority;
                var currentCategory = await references.CategoryNameAsync(ticket.CategoryId, ct);
                var categoryChanges = request.HasCategoryId && request.CategoryId != ticket.CategoryId;
                var dueDateChanges = request.HasDueAt && request.DueAt != ticket.DueAt;

                ticket.Edit(
                    new TicketEdit(
                        request.Subject ?? ticket.Subject,
                        request.Description ?? ticket.Description,
                        request.Priority ?? ticket.Priority,
                        categoryChanges ? request.CategoryId : ticket.CategoryId,
                        categoryChanges
                            ? await references.ResolveCategoryAsync(ticket.DepartmentId, request.CategoryId, ct)
                            : currentCategory,
                        dueDateChanges ? references.ResolveDueDate(request.DueAt) : ticket.DueAt,
                        request.Tags is null
                            ? ticket.Tags
                            : await references.ResolveTagsAsync(ticket.OrganizationId, request.Tags, ct)),
                    currentCategory,
                    userId,
                    now);

                if (ticket.Priority != priority)
                {
                    await sla.FollowAsync(ticket, now, ct);
                }

                return await db.SaveChangesAsync(ct);
            },
            cancellationToken);

        return await reader.FindAsync(viewer, ticketId, cancellationToken) ?? throw new NotFoundException();
    }
}

public sealed class AssignTicketHandler(
    IApplicationDbContext db,
    TicketViewerReader viewers,
    TicketReferences references,
    TicketReader reader,
    SlaTracker sla,
    TimeProvider timeProvider)
{
    /// <summary>Returns null when the ticket went to a department whose tickets the caller cannot see.</summary>
    public async Task<TicketDetail?> HandleAsync(
        Guid userId, Guid ticketId, AssignTicketRequest request, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        await db.ExecuteInTransactionAsync(
            async ct =>
            {
                var ticket = await db.LoadForChangeAsync(viewer, ticketId, ct);
                viewer.Demand(Permissions.TicketsAssign, ticket.DepartmentId);
                ticket.EnsureVersion(request.Version);

                var (placement, names) = await references.ResolvePlacementAsync(
                    ticket.OrganizationId, request.DepartmentId ?? ticket.DepartmentId, request.TeamId, request.AssigneeId, ct);
                var now = timeProvider.GetUtcNow();
                var departmentId = ticket.DepartmentId;
                ticket.Place(placement, await references.CurrentNamesAsync(ticket, ct), names, userId, now);

                if (ticket.DepartmentId != departmentId)
                {
                    await sla.FollowAsync(ticket, now, ct);
                }

                return await db.SaveChangesAsync(ct);
            },
            cancellationToken);

        return await reader.FindAsync(viewer, ticketId, cancellationToken);
    }
}

public sealed class ChangeTicketStatusHandler(
    IApplicationDbContext db,
    TicketViewerReader viewers,
    TicketReferences references,
    TicketReader reader,
    SlaTracker sla,
    TimeProvider timeProvider)
{
    public async Task<TicketDetail> HandleAsync(
        Guid userId, Guid ticketId, ChangeTicketStatusRequest request, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        await db.ExecuteInTransactionAsync(
            async ct =>
            {
                var ticket = await db.LoadForChangeAsync(viewer, ticketId, ct);

                if (!viewer.MayMoveTo(request.Status, ticket.DepartmentId))
                {
                    throw new AccessDeniedException("You cannot give this ticket that status.");
                }

                ticket.EnsureVersion(request.Version);
                var now = timeProvider.GetUtcNow();
                ticket.ChangeStatus(request.Status, userId, now);

                if (request.Status == TicketStatus.Reopened)
                {
                    await references.ReleaseFromGoneAssigneeAsync(ticket, userId, now, ct);
                }

                await sla.FollowAsync(ticket, now, ct);
                return await db.SaveChangesAsync(ct);
            },
            cancellationToken);

        return await reader.FindAsync(viewer, ticketId, cancellationToken) ?? throw new NotFoundException();
    }
}

public sealed class DeleteTicketHandler(
    IApplicationDbContext db, TicketViewerReader viewers, SlaTracker sla, TimeProvider timeProvider)
{
    public async Task HandleAsync(Guid userId, Guid ticketId, int version, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        await db.ExecuteInTransactionAsync(
            async ct =>
            {
                var ticket = await db.LoadForChangeAsync(viewer, ticketId, ct);
                viewer.Demand(Permissions.TicketsDelete, ticket.DepartmentId);
                ticket.EnsureVersion(version);
                var now = timeProvider.GetUtcNow();
                ticket.Delete(userId, now);
                await sla.FollowAsync(ticket, now, ct);
                return await db.SaveChangesAsync(ct);
            },
            cancellationToken);
    }
}
