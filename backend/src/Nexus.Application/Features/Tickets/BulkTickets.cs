using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Sla;
using Nexus.Application.Identity;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;
using Nexus.Domain.Exceptions;

namespace Nexus.Application.Features.Tickets;

/// <summary>
/// One change for many tickets. They are given either one by one or by the filter of a list, and get
/// exactly one of the three changes.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BulkTicketsRequest
{
    public const int MaxTickets = 500;

    /// <summary>Each with the version the caller saw. A ticket that has changed since then is left alone.</summary>
    public IReadOnlyList<BulkTicket>? Tickets { get; init; }

    /// <summary>Every ticket that matches when the request arrives.</summary>
    public TicketCriteria? Filter { get; init; }

    public TicketStatus? Status { get; init; }

    public TicketPriority? Priority { get; init; }

    public BulkPlacement? Placement { get; init; }
}

public sealed record BulkTicket(Guid Id, int Version);

/// <summary>Where every one of the tickets goes. A missing team or assignee is cleared.</summary>
public sealed record BulkPlacement(Guid DepartmentId, Guid? TeamId = null, Guid? AssigneeId = null);

/// <param name="Unchanged">Tickets that already were as requested.</param>
public sealed record BulkResult(int Total, int Changed, int Unchanged, IReadOnlyList<BulkFailure> Failures);

/// <param name="Number">Missing, like the subject, when the caller cannot see the ticket.</param>
/// <param name="Code">The code that the same change to this one ticket would have been refused with.</param>
public sealed record BulkFailure(Guid Id, string? Number, string? Subject, string Code, string Reason);

internal sealed class BulkTicketsRequestValidator : AbstractValidator<BulkTicketsRequest>
{
    public BulkTicketsRequestValidator()
    {
        RuleFor(r => r)
            .Must(r => r.Tickets is null != r.Filter is null)
            .OverridePropertyName("tickets").WithMessage("Send either tickets or a filter.");
        RuleFor(r => r)
            .Must(r => new object?[] { r.Status, r.Priority, r.Placement }.Count(change => change is not null) == 1)
            .OverridePropertyName("status").WithMessage("Send one of status, priority and placement.");

        When(r => r.Tickets is not null, () => RuleFor(r => r.Tickets!)
            .Cascade(CascadeMode.Stop)
            .Must(tickets => tickets.Count is > 0 and <= BulkTicketsRequest.MaxTickets)
            .WithMessage($"Send 1 to {BulkTicketsRequest.MaxTickets} tickets.")
            .Must(tickets => tickets.All(t => t is { Version: > 0 }))
            .WithMessage("Send the version of each ticket that the change is based on.")
            .Must(tickets => tickets.DistinctBy(t => t.Id).Count() == tickets.Count)
            .WithMessage("Send each ticket once."));
        RuleFor(r => r.Filter!).SetValidator(new TicketCriteriaValidator()).When(r => r.Filter is not null);
        RuleFor(r => r.Status).IsInEnum().WithMessage("Choose a status.");
        RuleFor(r => r.Priority).IsInEnum().WithMessage("Choose a priority.");
    }
}

/// <summary>
/// Changes tickets one after the other, each in a transaction of its own with its own permission check,
/// version check, history and outbox message. One that is refused does not stop the others.
/// </summary>
/// <remarks>
/// First the tickets and their versions are decided and stored under the idempotency key. A repeated
/// request therefore works on the same tickets, even if others match the filter by then, takes over what
/// the first one finished, and completes what it did not.
/// </remarks>
public sealed class BulkTicketsHandler(
    IApplicationDbContext db,
    IIdempotentExecutor idempotency,
    TicketViewerReader viewers,
    TicketFilter filter,
    TicketReferences references,
    SlaTracker sla,
    TimeProvider timeProvider)
{
    public async Task<BulkResult> HandleAsync(
        Guid userId, BulkTicketsRequest request, string? idempotencyKey, CancellationToken cancellationToken)
    {
        if (idempotencyKey is null)
        {
            throw new RequestValidationException("idempotencyKey", "Send an Idempotency-Key header with a bulk change.");
        }

        var viewer = await viewers.GetAsync(userId, cancellationToken);
        EnsureRoleAllows(viewer, request);

        var plan = await idempotency.ExecuteAsync(
            new IdempotentRequest(userId, idempotencyKey, "tickets.bulk", request),
            ct => PlanAsync(viewer, request, ct),
            cancellationToken);

        var changed = 0;
        var unchanged = 0;
        var refusals = new List<(Guid Id, string Code, string Reason)>();

        foreach (var ticket in plan.Tickets)
        {
            try
            {
                var isChanged = await idempotency.ExecuteAsync(
                    new IdempotentRequest(
                        userId, KeyFor(idempotencyKey, ticket.Id), $"tickets.bulk:{ticket.Id}", new { ticket.Version }),
                    ct => ChangeAsync(viewer, ticket, request, plan, ct),
                    cancellationToken);

                if (isChanged)
                {
                    changed++;
                }
                else
                {
                    unchanged++;
                }
            }
            catch (Exception exception) when (Refusal(exception) is not null)
            {
                var (code, reason) = Refusal(exception)!.Value;
                refusals.Add((ticket.Id, code, reason));
            }
        }

        return new BulkResult(
            plan.Tickets.Count, changed, unchanged, await DescribeAsync(viewer, refusals, cancellationToken));
    }

    /// <summary>
    /// A role that can never make this change is refused as a whole, as by the endpoint for one ticket.
    /// Whether it applies to a particular ticket is decided for each of them.
    /// </summary>
    private static void EnsureRoleAllows(TicketViewer viewer, BulkTicketsRequest request)
    {
        var permission = request switch
        {
            { Placement: not null } => Permissions.TicketsAssign,
            { Status: TicketStatus.Reopened } => Permissions.TicketsReopen,
            { Status: TicketStatus.Closed } => Permissions.TicketsClose,
            _ => Permissions.TicketsUpdate,
        };

        if (!viewer.May(permission))
        {
            throw new AccessDeniedException("Your role does not include this. Ask an administrator if you need it.");
        }
    }

    private async Task<Plan> PlanAsync(TicketViewer viewer, BulkTicketsRequest request, CancellationToken cancellationToken)
    {
        // The same for every ticket, so a mistake here is reported once, next to its field.
        var placement = request.Placement is { } p
            ? await references.ResolvePlacementAsync(
                viewer.OrganizationId, p.DepartmentId, p.TeamId, p.AssigneeId, cancellationToken)
            : default;

        var tickets = request.Tickets ?? await MatchingAsync(viewer, request.Filter!, cancellationToken);
        return new Plan(tickets, placement.Placement, placement.Names);
    }

    private async Task<IReadOnlyList<BulkTicket>> MatchingAsync(
        TicketViewer viewer, TicketCriteria criteria, CancellationToken cancellationToken)
    {
        var tickets = await filter.Apply(viewer, criteria)
            .OrderBy(t => t.Id)
            .Select(t => new BulkTicket(t.Id, t.Version))
            .Take(BulkTicketsRequest.MaxTickets + 1)
            .ToListAsync(cancellationToken);

        return tickets.Count <= BulkTicketsRequest.MaxTickets
            ? tickets
            : throw new DomainException(
                "bulk.too_many_tickets",
                $"More than {BulkTicketsRequest.MaxTickets} tickets match. Narrow the filter and change them in parts.");
    }

    private async Task<bool> ChangeAsync(
        TicketViewer viewer, BulkTicket target, BulkTicketsRequest request, Plan plan, CancellationToken cancellationToken)
    {
        var ticket = await db.LoadForChangeAsync(viewer, target.Id, cancellationToken);
        var now = timeProvider.GetUtcNow();
        bool isChanged;

        if (request.Status is { } status)
        {
            if (!viewer.MayMoveTo(status, ticket.DepartmentId))
            {
                throw new AccessDeniedException("You cannot give this ticket that status.");
            }

            ticket.EnsureVersion(target.Version);
            isChanged = ticket.Status != status;

            if (isChanged)
            {
                ticket.ChangeStatus(status, viewer.UserId, now);

                if (status == TicketStatus.Reopened)
                {
                    await references.ReleaseFromGoneAssigneeAsync(ticket, viewer.UserId, now, cancellationToken);
                }
            }
        }
        else if (request.Priority is { } priority)
        {
            viewer.Demand(Permissions.TicketsUpdate, ticket.DepartmentId);
            ticket.EnsureVersion(target.Version);
            isChanged = ticket.ChangePriority(priority, viewer.UserId, now);
        }
        else
        {
            viewer.Demand(Permissions.TicketsAssign, ticket.DepartmentId);
            ticket.EnsureVersion(target.Version);
            await references.EnsureStillUsableAsync(ticket.OrganizationId, plan.Placement!, cancellationToken);
            isChanged = ticket.Place(
                plan.Placement!,
                await references.CurrentNamesAsync(ticket, cancellationToken),
                plan.Names!,
                viewer.UserId,
                now);
        }

        if (isChanged)
        {
            await sla.FollowAsync(ticket, now, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        return isChanged;
    }

    /// <summary>What a person can be told about, as opposed to a fault, which ends the whole request.</summary>
    private static (string Code, string Reason)? Refusal(Exception exception) => exception switch
    {
        NotFoundException => ("resource.not_found", "It was deleted, or you no longer have access to it."),
        AccessDeniedException => ("auth.forbidden", exception.Message),
        DbUpdateConcurrencyException =>
            ("concurrency.conflict", "Someone else changed it in the meantime, so it was left as it is."),
        DomainException domain => (domain.Code, domain.Message),
        _ => null,
    };

    /// <summary>Adds number and subject, but only of tickets that the caller can see.</summary>
    private async Task<IReadOnlyList<BulkFailure>> DescribeAsync(
        TicketViewer viewer, List<(Guid Id, string Code, string Reason)> refusals, CancellationToken cancellationToken)
    {
        if (refusals.Count == 0)
        {
            return [];
        }

        var ids = refusals.Select(r => r.Id).ToArray();
        var visible = await db.Tickets
            .VisibleTo(viewer)
            .Where(t => ids.Contains(t.Id))
            .Select(t => new { t.Id, t.Number, t.Subject })
            .ToDictionaryAsync(t => t.Id, cancellationToken);

        return [.. refusals.Select(r => visible.TryGetValue(r.Id, out var ticket)
            ? new BulkFailure(r.Id, TicketNumber.Format(ticket.Number), ticket.Subject, r.Code, r.Reason)
            : new BulkFailure(r.Id, null, null, r.Code, r.Reason))];
    }

    /// <summary>A key of its own for each ticket, which only this request can arrive at again.</summary>
    private static string KeyFor(string key, Guid ticketId) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{key}:{ticketId}")));

    /// <summary>What a request will do, as decided when it first arrived.</summary>
    internal sealed record Plan(IReadOnlyList<BulkTicket> Tickets, TicketPlacement? Placement, PlacementNames? Names);
}
