using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Nexus.Application.Common;
using Nexus.Application.Features.Sla;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Automation;

/// <summary>
/// Works through the automation events: workflow rules for tickets that people opened or changed, and
/// escalations for targets that are close or missed.
/// </summary>
public sealed class AutomationRunner(
    IApplicationDbContext db,
    IQueueSql queue,
    SlaTracker sla,
    TicketReferences references,
    TimeProvider timeProvider,
    ILogger<AutomationRunner> logger) : QueueRunner<AutomationEvent>(db, queue, timeProvider, logger)
{
    private readonly IApplicationDbContext db = db;

    protected override async Task HandleAsync(AutomationEvent work, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await RunAsync(work, now, cancellationToken);
        db.AutomationEvents.Remove(work);
    }

    protected override void OnGivenUp(AutomationEvent work, DateTimeOffset now) =>
        db.TicketHistory.Add(TicketHistoryEntry.Create(
            work.TicketId, actorId: null, TicketAction.AutomationFailed, now,
            [new TicketChange("reason", null, "An unexpected error. An administrator can have it tried again.")],
            isInternal: true));

    private async Task RunAsync(AutomationEvent next, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var ticket = await db.Tickets
            .Include(t => t.Tags)
            .Include(t => t.Assignments.Where(a => a.EndedAt == null))
            .SingleOrDefaultAsync(t => t.Id == next.TicketId && t.DeletedAt == null, cancellationToken);

        // Nobody has to act on a finished ticket any more.
        if (ticket is null or { Status: TicketStatus.Resolved or TicketStatus.Closed })
        {
            return;
        }

        var version = ticket.Version;

        if (next.Kind == AutomationEventKind.TicketChanged)
        {
            await RunRulesAsync(next, ticket, now, cancellationToken);
        }
        else
        {
            await EscalateAsync(next, ticket, now, cancellationToken);
        }

        if (ticket.Version != version)
        {
            await sla.FollowAsync(ticket, now, cancellationToken);
        }
    }

    /// <summary>
    /// All rules are chosen before the first one runs. What one of them changes neither starts nor stops
    /// another; it only can be changed again by a later one.
    /// </summary>
    private async Task RunRulesAsync(AutomationEvent next, Ticket ticket, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var current = new RuleFacts(ticket.DepartmentId, ticket.CategoryId, ticket.Priority);
        var rules = await db.WorkflowRules
            .AsNoTracking()
            .Where(r => r.OrganizationId == ticket.OrganizationId && r.IsActive)
            .OrderBy(r => r.Position).ThenBy(r => r.Id)
            .ToListAsync(cancellationToken);

        foreach (var rule in rules.FindAll(r => r.BeginsToMatch(next.Before, next.After!) && r.Matches(current)))
        {
            var (isChanged, problem) = await ApplyAsync(ticket, rule.TeamId, rule.AssigneeId, rule.SetPriority, now, cancellationToken);
            var outcome = problem is not null ? WorkflowOutcome.Failed
                : isChanged ? WorkflowOutcome.Applied : WorkflowOutcome.Unchanged;

            db.WorkflowExecutions.Add(WorkflowExecution.Create(rule.Id, next, outcome, problem, now));
            Record(ticket, TicketAction.RuleApplied, isChanged, problem, now, new TicketChange("rule", null, rule.Name));
        }
    }

    private async Task EscalateAsync(AutomationEvent next, Ticket ticket, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var kind = next.Target!.Value;
        var trigger = next.Kind == AutomationEventKind.SlaBreached ? EscalationTrigger.Breached : EscalationTrigger.Approaching;

        // The answer may have arrived since the deadline was noticed.
        if (!await db.SlaTracking.AnyAsync(
            s => s.TicketId == ticket.Id && s.Kind == kind && s.CompletedAt == null, cancellationToken))
        {
            return;
        }

        var policies = await db.SlaPolicies
            .AsNoTracking()
            .Include(p => p.Escalations)
            .Where(p => p.OrganizationId == ticket.OrganizationId
                && (p.DepartmentId == ticket.DepartmentId || p.DepartmentId == null))
            .ToListAsync(cancellationToken);
        var policy = policies.Find(p => p.DepartmentId is not null) ?? policies.FirstOrDefault();

        foreach (var escalation in (policy?.Escalations ?? [])
            .Where(e => e.Kind == kind && e.Trigger == trigger)
            .OrderBy(e => e.Position))
        {
            // Members are ordered from Critical to Low. An escalation never lowers a priority.
            var priority = escalation.Priority < ticket.Priority ? escalation.Priority : null;
            var (isChanged, problem) = await ApplyAsync(ticket, escalation.TeamId, null, priority, now, cancellationToken);
            Record(
                ticket, TicketAction.Escalated, isChanged, problem, now,
                new TicketChange("target", null, kind.ToString()), new TicketChange("trigger", null, trigger.ToString()));
        }
    }

    /// <summary>
    /// Changes the ticket, or nothing at all when the team or person can no longer be used. The reason is
    /// for the people who look after the rules.
    /// </summary>
    private async Task<(bool IsChanged, string? Problem)> ApplyAsync(
        Ticket ticket, Guid? teamId, Guid? assigneeId, TicketPriority? priority, DateTimeOffset now, CancellationToken cancellationToken)
    {
        TicketPlacement? target = null;
        var isInPlace = teamId is null || (ticket.TeamId == teamId && (assigneeId is null || assigneeId == ticket.AssigneeId));

        if (teamId is not null)
        {
            if (await references.TeamProblemAsync(ticket.DepartmentId, teamId.Value, assigneeId, cancellationToken) is { } problem)
            {
                return (false, problem);
            }

            if (!isInPlace)
            {
                // Whoever has the ticket keeps it if they belong to the new team.
                var staysAssigned = assigneeId is null && ticket.AssigneeId is not null && await references
                    .AssignableUsers(ticket.OrganizationId, [ticket.DepartmentId], teamId)
                    .AnyAsync(u => u.Id == ticket.AssigneeId, cancellationToken);
                target = new TicketPlacement(ticket.DepartmentId, teamId, staysAssigned ? ticket.AssigneeId : assigneeId);
            }
        }

        var isChanged = priority is { } next && ticket.ChangePriority(next, actorId: null, now);

        if (target is not null)
        {
            var before = await references.CurrentNamesAsync(ticket, cancellationToken);
            var (_, after) = await references.ResolvePlacementAsync(
                ticket.OrganizationId, target.DepartmentId, target.TeamId, target.AssigneeId, cancellationToken);
            isChanged |= ticket.Place(target, before, after, actorId: null, now);
        }

        return (isChanged, null);
    }

    /// <summary>
    /// Says why the ticket changed, or that something did not work. Internal: which rules there are is not
    /// the requester's business. What did change has entries of its own, which they see like any other.
    /// </summary>
    private void Record(
        Ticket ticket, TicketAction action, bool isChanged, string? problem, DateTimeOffset now, params TicketChange[] details)
    {
        if (problem is not null)
        {
            db.TicketHistory.Add(TicketHistoryEntry.Create(
                ticket.Id, actorId: null, TicketAction.AutomationFailed, now,
                [.. details, new TicketChange("reason", null, problem)], isInternal: true));
        }
        else if (isChanged)
        {
            db.TicketHistory.Add(TicketHistoryEntry.Create(ticket.Id, actorId: null, action, now, details, isInternal: true));
        }
    }
}
