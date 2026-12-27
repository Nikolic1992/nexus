using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Interfaces;
using Nexus.Domain.Common;
using Nexus.Domain.Entities;

namespace Nexus.Application.Features.Audit;

/// <param name="Actor">Null for what NEXUS did by itself.</param>
/// <param name="Action">The entity and what happened to it, such as "sla_policy.changed".</param>
/// <param name="EntityName">What it was called then: a ticket's number, a policy's name.</param>
public sealed record AuditLogItem(
    Guid Id,
    DateTimeOffset OccurredAt,
    PersonReference? Actor,
    string Action,
    string EntityType,
    Guid EntityId,
    string? EntityName,
    IReadOnlyList<AuditChange> Changes);

/// <summary>Newest first. All filters have to apply; of repeated values any one.</summary>
public sealed record AuditLogQuery : IPagedQuery
{
    /// <summary>For what NEXUS did by itself.</summary>
    public const string System = "none";

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 50;

    public string[] Action { get; init => field = value ?? []; } = [];

    public string[] EntityType { get; init => field = value ?? []; } = [];

    public Guid? EntityId { get; init; }

    /// <summary>A person's identifier, or "none" for what NEXUS did by itself.</summary>
    public string? Actor { get; init; }

    /// <summary>First day. Days follow the organisation's time zone.</summary>
    public DateOnly? From { get; init; }

    /// <summary>Last day, included.</summary>
    public DateOnly? To { get; init; }
}

internal sealed class AuditLogQueryValidator : AbstractValidator<AuditLogQuery>
{
    public AuditLogQueryValidator()
    {
        this.Paged();
        RuleFor(q => q.Action)
            .Must(values => values.All(AuditActions.All.Contains)).WithMessage("Unknown action.");
        RuleFor(q => q.EntityType)
            .Must(values => values.All(AuditEntities.All.Contains)).WithMessage($"Use any of: {string.Join(", ", AuditEntities.All)}.");
        RuleFor(q => q.Actor)
            .Must(value => value is null or AuditLogQuery.System || Guid.TryParse(value, out _))
            .WithMessage("Use \"none\" or a person's identifier.");
        RuleFor(q => q.From).SensibleDate();
        RuleFor(q => q.To).SensibleDate();
    }
}

public sealed class ListAuditLogHandler(IApplicationDbContext db, TicketViewerReader viewers)
{
    public async Task<PagedResult<AuditLogItem>> HandleAsync(
        Guid userId, AuditLogQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        // The log speaks of every ticket, internal notes included. The permission alone must not open that
        // to somebody whose own tickets end at their department.
        if (!viewer.SeesWholeOrganization)
        {
            throw new AccessDeniedException("The audit log covers the whole organisation, and your role does not.");
        }

        var entries = Filter(viewer, query);
        var page = await (
            from entry in entries
            from actor in db.Users.Where(u => u.Id == entry.ActorId).DefaultIfEmpty()
            orderby entry.OccurredAt descending, entry.Id descending
            select new AuditLogItem(
                entry.Id,
                entry.OccurredAt,
                actor == null ? null : new PersonReference(actor.Id, actor.DisplayName),
                entry.Action,
                entry.EntityType,
                entry.EntityId,
                entry.EntityName,
                entry.Changes))
            .TakePage(query)
            .ToListAsync(cancellationToken);

        return new PagedResult<AuditLogItem>(
            page, query.Page, query.PageSize, await entries.CountAsync(cancellationToken));
    }

    private IQueryable<AuditEntry> Filter(TicketViewer viewer, AuditLogQuery query)
    {
        var entries = db.AuditLog.AsNoTracking().Where(a => a.OrganizationId == viewer.OrganizationId);

        if (query.Action.Length > 0)
        {
            entries = entries.Where(a => query.Action.Contains(a.Action));
        }

        if (query.EntityType.Length > 0)
        {
            entries = entries.Where(a => query.EntityType.Contains(a.EntityType));
        }

        if (query.EntityId is { } entityId)
        {
            entries = entries.Where(a => a.EntityId == entityId);
        }

        if (query.Actor is { } actor)
        {
            Guid? actorId = actor == AuditLogQuery.System ? null : Guid.Parse(actor);
            entries = entries.Where(a => a.ActorId == actorId);
        }

        if (query.From is { } from)
        {
            var start = viewer.TimeZone.StartOfDay(from);
            entries = entries.Where(a => a.OccurredAt >= start);
        }

        if (query.To is { } to)
        {
            var end = viewer.TimeZone.StartOfDay(to.AddDays(1));
            entries = entries.Where(a => a.OccurredAt < end);
        }

        return entries;
    }
}
