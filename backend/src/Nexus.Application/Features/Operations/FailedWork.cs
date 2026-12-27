using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Audit;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;

namespace Nexus.Application.Features.Operations;

/// <param name="Queue">
/// "AutomationEvent" for rules and escalations, "OutboxMessage" for events that others have to hear about.
/// </param>
/// <param name="Type">What had happened, such as "SlaBreached" or "ticket.created".</param>
/// <param name="Ticket">Null when the caller cannot see it, or it no longer exists.</param>
/// <param name="LastError">The kind of failure. The log has the rest, under the same identifier.</param>
public sealed record FailedWorkItem(
    Guid Id,
    string Queue,
    string Type,
    FailedWorkTicket? Ticket,
    string? LastError,
    DateTimeOffset OccurredAt,
    DateTimeOffset FailedAt);

public sealed record FailedWorkTicket(Guid Id, string Number, string Subject);

/// <summary>Newest failure first.</summary>
public sealed record FailedWorkQuery : IPagedQuery
{
    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 25;
}

internal sealed class FailedWorkQueryValidator : AbstractValidator<FailedWorkQuery>
{
    public FailedWorkQueryValidator() => this.Paged();
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RetryFailedWorkRequest(IReadOnlyList<Guid> Ids);

internal sealed class RetryFailedWorkRequestValidator : AbstractValidator<RetryFailedWorkRequest>
{
    public RetryFailedWorkRequestValidator() => RuleFor(r => r.Ids)
        .Must(ids => ids is { Count: > 0 and <= Paging.MaxPageSize })
        .WithMessage($"Send 1 to {Paging.MaxPageSize} identifiers.");
}

/// <param name="Retried">
/// How many are waiting again. Those that somebody else was faster with, or that do not exist, are not counted.
/// </param>
public sealed record RetryResult(int Retried);

/// <summary>Background work that failed eight times. It waits here until somebody has it tried again.</summary>
public sealed class FailedWorkHandler(
    IApplicationDbContext db, IQueueSql queue, TicketViewerReader viewers, AuditTrail audit, TimeProvider timeProvider)
{
    public async Task<PagedResult<FailedWorkItem>> ListAsync(
        Guid userId, FailedWorkQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var failed = InOrganization(viewer);
        var page = await (
            from work in failed
            from ticket in db.Tickets.VisibleTo(viewer).Where(t => t.Id == work.TicketId).DefaultIfEmpty()
            orderby work.FailedAt descending, work.Id descending
            select new
            {
                Work = work,
                Ticket = ticket == null ? null : new { ticket.Id, ticket.Number, ticket.Subject },
            })
            .TakePage(query)
            .ToListAsync(cancellationToken);

        return new PagedResult<FailedWorkItem>(
            [.. page.Select(p => new FailedWorkItem(
                p.Work.Id,
                p.Work.Queue,
                p.Work.Type,
                p.Ticket is null ? null : new FailedWorkTicket(p.Ticket.Id, TicketNumber.Format(p.Ticket.Number), p.Ticket.Subject),
                p.Work.LastError,
                p.Work.OccurredAt,
                p.Work.FailedAt))],
            query.Page,
            query.PageSize,
            await failed.CountAsync(cancellationToken));
    }

    public async Task<RetryResult> RetryAsync(Guid userId, RetryFailedWorkRequest request, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var count = await db.ExecuteInTransactionAsync(
            async ct =>
            {
                var known = await InOrganization(viewer).Where(w => request.Ids.Contains(w.Id)).ToListAsync(ct);
                var retried = 0;

                // In one order, so that two administrators with the same list wait instead of deadlocking.
                foreach (var row in known.OrderBy(w => w.Id))
                {
                    QueuedWork? work = row.Queue == nameof(OutboxMessage)
                        ? await queue.LockAsync<OutboxMessage>(row.Id, ct)
                        : await queue.LockAsync<AutomationEvent>(row.Id, ct);

                    if (work is not { FailedAt: not null })
                    {
                        continue;
                    }

                    work.TryAgain(timeProvider.GetUtcNow());
                    audit.Record(
                        viewer.OrganizationId, userId, AuditActions.WorkRetried,
                        new AuditSubject(AuditEntities.FailedWork, row.Id, $"{row.Queue} {row.Type}"));
                    retried++;
                }

                await db.SaveChangesAsync(ct);
                return retried;
            },
            cancellationToken);
        return new RetryResult(count);
    }

    /// <summary>Work whose ticket cannot be told belongs to everybody who may look here, or nobody would see it.</summary>
    private IQueryable<FailedWorkRow> InOrganization(TicketViewer viewer) => queue.Failed()
        .Where(w => !db.Tickets.Any(t => t.Id == w.TicketId && t.OrganizationId != viewer.OrganizationId));
}
