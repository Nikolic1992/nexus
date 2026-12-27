using System.Globalization;
using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Audit;
using Nexus.Application.Features.Sla;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Automation;

/// <param name="Priorities">Any of these. Empty for every priority.</param>
/// <param name="SetPriority">The new priority, when the rule changes it.</param>
/// <param name="Problem">Why the rule cannot work at present, such as a team that is no longer active.</param>
/// <param name="LastRun">Null when it has not run yet.</param>
public sealed record WorkflowRuleItem(
    Guid Id,
    string Name,
    bool IsActive,
    int Position,
    NamedReference? Department,
    NamedReference? Category,
    IReadOnlyList<TicketPriority> Priorities,
    NamedReference? Team,
    PersonReference? Assignee,
    TicketPriority? SetPriority,
    string? Problem,
    WorkflowRun? LastRun,
    int Version,
    DateTimeOffset UpdatedAt);

public sealed record WorkflowRun(WorkflowOutcome Outcome, DateTimeOffset OccurredAt);

/// <param name="Ticket">Null when the caller cannot see it.</param>
/// <param name="Detail">Why it failed.</param>
public sealed record WorkflowExecutionItem(
    Guid Id, WorkflowTicket? Ticket, WorkflowOutcome Outcome, string? Detail, DateTimeOffset OccurredAt);

public sealed record WorkflowTicket(Guid Id, string Number, string Subject);

/// <param name="Version">The version the change is based on. Not used when creating.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowRuleRequest(
    string Name,
    bool IsActive,
    int Position,
    Guid? DepartmentId = null,
    Guid? CategoryId = null,
    IReadOnlyList<TicketPriority>? Priorities = null,
    Guid? TeamId = null,
    Guid? AssigneeId = null,
    TicketPriority? SetPriority = null,
    int Version = 0);

public sealed record WorkflowRuleQuery : ManagedListQuery;

internal sealed class WorkflowRuleQueryValidator : AbstractValidator<WorkflowRuleQuery>
{
    public WorkflowRuleQueryValidator() => this.Managed(WorkflowRuleHandler.Sorting);
}

internal sealed class WorkflowRuleRequestValidator : AbstractValidator<WorkflowRuleRequest>
{
    public WorkflowRuleRequestValidator()
    {
        RuleFor(r => r.Name).SingleLine(WorkflowRule.NameMaxLength, "Enter a name.");
        RuleFor(r => r.Position)
            .InclusiveBetween(1, WorkflowRule.MaxPosition).WithMessage($"Use a number from 1 to {WorkflowRule.MaxPosition}.");
        RuleFor(r => r.Priorities)
            .Must(priorities => priorities is null || priorities.All(Enum.IsDefined)).WithMessage("Unknown priority.");
        RuleFor(r => r.SetPriority).IsInEnum().WithMessage("Choose a priority.");
        RuleFor(r => r)
            .Must(r => r.DepartmentId is not null || r.CategoryId is not null || r.Priorities is { Count: > 0 })
            .OverridePropertyName("priorities").WithMessage("Choose at least one condition.");
        RuleFor(r => r)
            .Must(r => r.TeamId is not null || r.SetPriority is not null)
            .OverridePropertyName("teamId").WithMessage("Choose at least one action.");
        RuleFor(r => r)
            .Must(r => r.TeamId is null || r.DepartmentId is not null)
            .OverridePropertyName("departmentId").WithMessage("Choose the department whose tickets the team gets.");
        RuleFor(r => r)
            .Must(r => r.AssigneeId is null || r.TeamId is not null)
            .OverridePropertyName("assigneeId").WithMessage("Choose the person's team as well.");
    }
}

public sealed class WorkflowRuleHandler(
    IApplicationDbContext db, IAutomationSql sql, TicketViewerReader viewers, TicketReferences references, AuditTrail audit)
{
    internal static readonly SortMap<WorkflowRule> Sorting = new SortMap<WorkflowRule>()
        .Add("position", r => r.Position)
        .Add("name", r => r.Name)
        .Add("isActive", r => r.IsActive)
        .Add("updatedAt", r => r.UpdatedAt);

    public async Task<PagedResult<WorkflowRuleItem>> ListAsync(
        Guid userId, WorkflowRuleQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var rules = db.WorkflowRules.AsNoTracking().Where(r => r.OrganizationId == viewer.OrganizationId);
        var page = await Sorting.Apply(rules, query.Sort, "position,name")
            .ThenBy(r => r.Id)
            .TakePage(query)
            .ToListAsync(cancellationToken);

        return new PagedResult<WorkflowRuleItem>(
            await ToItemsAsync(page, cancellationToken), query.Page, query.PageSize, await rules.CountAsync(cancellationToken));
    }

    public async Task<WorkflowRuleItem> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var rule = await db.WorkflowRules
            .AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == id && r.OrganizationId == viewer.OrganizationId, cancellationToken)
            ?? throw new NotFoundException();
        return (await ToItemsAsync([rule], cancellationToken))[0];
    }

    /// <summary>What a rule did, newest first.</summary>
    public async Task<PagedResult<WorkflowExecutionItem>> ListExecutionsAsync(
        Guid userId, Guid ruleId, ActivityQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        if (!await db.WorkflowRules.AnyAsync(r => r.Id == ruleId && r.OrganizationId == viewer.OrganizationId, cancellationToken))
        {
            throw new NotFoundException();
        }

        var executions = db.WorkflowExecutions.AsNoTracking().Where(e => e.RuleId == ruleId);
        var page = await (
            from execution in executions
            from ticket in db.Tickets.VisibleTo(viewer).Where(t => t.Id == execution.TicketId).DefaultIfEmpty()
            orderby execution.OccurredAt descending, execution.Id descending
            select new
            {
                execution.Id,
                Ticket = ticket == null ? null : new { ticket.Id, ticket.Number, ticket.Subject },
                execution.Outcome,
                execution.Detail,
                execution.OccurredAt,
            })
            .TakePage(query)
            .ToListAsync(cancellationToken);

        return new PagedResult<WorkflowExecutionItem>(
            [.. page.Select(e => new WorkflowExecutionItem(
                e.Id,
                e.Ticket is null ? null : new WorkflowTicket(e.Ticket.Id, TicketNumber.Format(e.Ticket.Number), e.Ticket.Subject),
                e.Outcome,
                e.Detail,
                e.OccurredAt))],
            query.Page,
            query.PageSize,
            await executions.CountAsync(cancellationToken));
    }

    public Task<WorkflowRuleItem> CreateAsync(Guid userId, WorkflowRuleRequest request, CancellationToken cancellationToken) =>
        SaveAsync(
            userId,
            null,
            async (viewer, ct) =>
            {
                var rule = WorkflowRule.Create(viewer.OrganizationId, await ResolveAsync(viewer, request, null, ct));
                db.WorkflowRules.Add(rule);
                return rule;
            },
            cancellationToken);

    public Task<WorkflowRuleItem> ReplaceAsync(
        Guid userId, Guid id, WorkflowRuleRequest request, CancellationToken cancellationToken) =>
        SaveAsync(
            userId,
            id,
            async (viewer, ct) =>
            {
                var rule = await FindAsync(viewer, id, request.Version, ct);
                rule.Change(await ResolveAsync(viewer, request, id, ct));
                return rule;
            },
            cancellationToken);

    /// <summary>What it did to tickets stays in their history. The list of its runs goes with it.</summary>
    public async Task DeleteAsync(Guid userId, Guid id, int version, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var rule = await FindAsync(viewer, id, version, cancellationToken);
        Audit(viewer, id, (await ToItemsAsync([rule], cancellationToken))[0], null);
        db.WorkflowRules.Remove(rule);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<WorkflowRuleItem> SaveAsync(
        Guid userId,
        Guid? existing,
        Func<TicketViewer, CancellationToken, Task<WorkflowRule>> change,
        CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        return await db.ExecuteInTransactionAsync(
            async ct =>
            {
                // One change after the other, so that two rules cannot take the same name at once.
                await sql.LockRulesAsync(exclusive: true, ct);
                var current = await db.WorkflowRules.AsNoTracking().Where(r => r.Id == existing).ToListAsync(ct);
                var before = (await ToItemsAsync(current, ct)).FirstOrDefault();
                var rule = await change(viewer, ct);
                await db.SaveChangesAsync(ct);
                var after = (await ToItemsAsync([rule], ct))[0];
                Audit(viewer, rule.Id, before, after);
                await db.SaveChangesAsync(ct);
                return after;
            },
            cancellationToken);
    }

    private void Audit(TicketViewer viewer, Guid id, WorkflowRuleItem? before, WorkflowRuleItem? after) => audit.Record(
        viewer.OrganizationId,
        viewer.UserId,
        before is null ? AuditActions.WorkflowRuleCreated
            : after is null ? AuditActions.WorkflowRuleDeleted : AuditActions.WorkflowRuleChanged,
        new AuditSubject(AuditEntities.WorkflowRule, id, (after ?? before)!.Name),
        AuditFields.Compare(Describe(before), Describe(after)));

    private static AuditFields? Describe(WorkflowRuleItem? rule) => rule is null
        ? null
        : new AuditFields()
            .Add("name", rule.Name)
            .Add("active", rule.IsActive ? "yes" : "no")
            .Add("position", rule.Position.ToString(CultureInfo.InvariantCulture))
            .Add("department", rule.Department?.Name)
            .Add("category", rule.Category?.Name)
            .Add("priorities", string.Join(", ", rule.Priorities))
            .Add("team", rule.Team?.Name)
            .Add("assignee", rule.Assignee?.DisplayName)
            .Add("setPriority", rule.SetPriority?.ToString());

    private async Task<WorkflowRule> FindAsync(TicketViewer viewer, Guid id, int version, CancellationToken cancellationToken)
    {
        var rule = await db.WorkflowRules
            .SingleOrDefaultAsync(r => r.Id == id && r.OrganizationId == viewer.OrganizationId, cancellationToken)
            ?? throw new NotFoundException();
        VersionCheck.Ensure(rule.Version, version);
        return rule;
    }

    private async Task<WorkflowRuleTerms> ResolveAsync(
        TicketViewer viewer, WorkflowRuleRequest request, Guid? ownId, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();

        if (await db.WorkflowRules.AnyAsync(
            r => r.OrganizationId == viewer.OrganizationId && r.Name == name && r.Id != ownId, cancellationToken))
        {
            throw new RequestValidationException("name", "There is already a rule with this name.");
        }

        if (request.DepartmentId is { } departmentId)
        {
            // Checks the team and the person as well, with the messages of the ticket forms.
            await references.ResolvePlacementAsync(
                viewer.OrganizationId, departmentId, request.TeamId, request.AssigneeId, cancellationToken);
        }

        if (request.CategoryId is { } categoryId && !await db.TicketCategories.AnyAsync(
            c => c.Id == categoryId
                && c.IsActive
                && (request.DepartmentId == null || c.DepartmentId == request.DepartmentId)
                && db.Departments.Any(d => d.Id == c.DepartmentId && d.OrganizationId == viewer.OrganizationId),
            cancellationToken))
        {
            throw new RequestValidationException("categoryId", "Choose a category of this department.");
        }

        return new WorkflowRuleTerms(
            name,
            request.IsActive,
            request.Position,
            request.DepartmentId,
            request.CategoryId,
            request.Priorities ?? [],
            request.TeamId,
            request.AssigneeId,
            request.SetPriority);
    }

    private async Task<List<WorkflowRuleItem>> ToItemsAsync(List<WorkflowRule> rules, CancellationToken cancellationToken)
    {
        var ids = rules.Select(r => r.Id).ToArray();
        var names = await db.WorkflowRules
            .Where(r => ids.Contains(r.Id))
            .Select(r => new
            {
                r.Id,
                Department = db.Departments.Where(d => d.Id == r.DepartmentId)
                    .Select(d => new { d.Id, d.Name, d.IsActive }).SingleOrDefault(),
                Category = db.TicketCategories.Where(c => c.Id == r.CategoryId)
                    .Select(c => new { c.Id, c.Name, c.IsActive }).SingleOrDefault(),
                Team = db.Teams.Where(t => t.Id == r.TeamId).Select(t => new NamedReference(t.Id, t.Name)).SingleOrDefault(),
                Assignee = db.Users.Where(u => u.Id == r.AssigneeId)
                    .Select(u => new PersonReference(u.Id, u.DisplayName)).SingleOrDefault(),
                LastRun = db.WorkflowExecutions.Where(e => e.RuleId == r.Id)
                    .OrderByDescending(e => e.OccurredAt).ThenByDescending(e => e.Id)
                    .Select(e => new WorkflowRun(e.Outcome, e.OccurredAt)).FirstOrDefault(),
            })
            .ToDictionaryAsync(r => r.Id, cancellationToken);
        var items = new List<WorkflowRuleItem>();

        foreach (var rule in rules)
        {
            var row = names[rule.Id];
            var problem = row switch
            {
                { Department.IsActive: false } => $"The department \"{row.Department.Name}\" is no longer active.",
                { Category.IsActive: false } => $"The category \"{row.Category.Name}\" is no longer active.",
                _ when rule is { TeamId: { } teamId, DepartmentId: { } departmentId } =>
                    await references.TeamProblemAsync(departmentId, teamId, rule.AssigneeId, cancellationToken),
                _ => null,
            };

            items.Add(new WorkflowRuleItem(
                rule.Id,
                rule.Name,
                rule.IsActive,
                rule.Position,
                row.Department is null ? null : new NamedReference(row.Department.Id, row.Department.Name),
                row.Category is null ? null : new NamedReference(row.Category.Id, row.Category.Name),
                rule.Priorities,
                row.Team,
                row.Assignee,
                rule.SetPriority,
                problem,
                row.LastRun,
                rule.Version,
                rule.UpdatedAt));
        }

        return items;
    }
}
