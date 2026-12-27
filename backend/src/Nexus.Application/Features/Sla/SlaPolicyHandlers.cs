using System.Globalization;
using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Audit;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Sla;

/// <param name="Department">Null for the policy that covers every department without one of its own.</param>
/// <param name="Targets">Working minutes for each priority. A priority that is missing is not measured.</param>
public sealed record SlaPolicyItem(
    Guid Id,
    string Name,
    NamedReference? Department,
    NamedReference BusinessHours,
    int WarningPercent,
    IReadOnlyList<SlaTargetTerms> Targets,
    IReadOnlyList<EscalationItem> Escalations,
    int Version,
    DateTimeOffset UpdatedAt);

/// <param name="Problem">Why it cannot work at present, such as a team that is no longer active.</param>
public sealed record EscalationItem(
    SlaKind Kind, EscalationTrigger Trigger, NamedReference? Team, TicketPriority? Priority, string? Problem);

/// <param name="Version">The version the change is based on. Not used when creating.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SlaPolicyRequest(
    string Name,
    Guid? DepartmentId,
    Guid BusinessHoursId,
    int WarningPercent,
    IReadOnlyList<SlaTargetTerms> Targets,
    IReadOnlyList<EscalationTerms>? Escalations = null,
    int Version = 0);

public sealed record SlaPolicyQuery : ManagedListQuery;

internal sealed class SlaPolicyQueryValidator : AbstractValidator<SlaPolicyQuery>
{
    public SlaPolicyQueryValidator() => this.Managed(SlaPolicyHandler.Sorting);
}

internal sealed class SlaPolicyRequestValidator : AbstractValidator<SlaPolicyRequest>
{
    public SlaPolicyRequestValidator()
    {
        RuleFor(r => r.Name).SingleLine(SlaPolicy.NameMaxLength, "Enter a name.");
        RuleFor(r => r.WarningPercent).InclusiveBetween(1, 99).WithMessage("Use 1 to 99 per cent.");
        RuleFor(r => r.Targets)
            .Cascade(CascadeMode.Stop)
            .Must(targets => targets is not null && targets.All(t => t is not null && Enum.IsDefined(t.Priority)))
            .WithMessage("Unknown priority.")
            .Must(targets => targets.DistinctBy(t => t.Priority).Count() == targets.Count).WithMessage("Send each priority once.")
            .Must(targets => targets.Any(t => t.FirstResponseMinutes is not null || t.ResolutionMinutes is not null))
            .WithMessage("Enter at least one target.")
            .Must(targets => targets.All(t => IsSensible(t.FirstResponseMinutes) && IsSensible(t.ResolutionMinutes)))
            .WithMessage($"A target is 1 to {SlaPolicy.MaxTargetMinutes} minutes long.");
        RuleFor(r => r.Escalations)
            .Must(escalations => escalations is null || escalations.Count <= SlaPolicy.MaxEscalations)
            .WithMessage($"Use {SlaPolicy.MaxEscalations} escalations or fewer.")
            .Must(escalations => escalations is null || escalations.All(e =>
                e is not null && Enum.IsDefined(e.Kind) && Enum.IsDefined(e.Trigger) && (e.Priority is null || Enum.IsDefined(e.Priority.Value))))
            .WithMessage("Unknown escalation.")
            .Must(escalations => escalations is null || escalations.All(e => e is null || e.TeamId is not null || e.Priority is not null))
            .WithMessage("Choose what each escalation does: a team, a priority or both.");
        RuleFor(r => r)
            .Must(r => r.DepartmentId is not null || r.Escalations is null || r.Escalations.All(e => e?.TeamId is null))
            .OverridePropertyName("escalations")
            .WithMessage("Only the policy of a department can hand tickets to a team.");
    }

    private static bool IsSensible(int? minutes) => minutes is null or (>= 1 and <= SlaPolicy.MaxTargetMinutes);
}

public sealed class SlaPolicyHandler(
    IApplicationDbContext db, TicketViewerReader viewers, SlaTracker sla, AuditTrail audit, TimeProvider timeProvider)
{
    internal static readonly SortMap<PolicyRow> Sorting = new SortMap<PolicyRow>()
        .Add("name", r => r.Policy.Name)
        .Add("department", r => r.Department!.Name, isMissing: r => r.Department == null)
        .Add("businessHours", r => r.Hours.Name)
        .Add("updatedAt", r => r.Policy.UpdatedAt);

    public async Task<PagedResult<SlaPolicyItem>> ListAsync(
        Guid userId, SlaPolicyQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var policies = db.SlaPolicies.AsNoTracking().Where(p => p.OrganizationId == viewer.OrganizationId);
        var ids = await Sorting.Apply(Rows(policies), query.Sort, "name")
            .ThenBy(r => r.Policy.Id)
            .TakePage(query)
            .Select(r => r.Policy.Id)
            .ToListAsync(cancellationToken);

        return new PagedResult<SlaPolicyItem>(
            await ToItemsAsync(ids, cancellationToken), query.Page, query.PageSize, await policies.CountAsync(cancellationToken));
    }

    public async Task<SlaPolicyItem> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        return await db.SlaPolicies.AnyAsync(p => p.Id == id && p.OrganizationId == viewer.OrganizationId, cancellationToken)
            ? (await ToItemsAsync([id], cancellationToken))[0]
            : throw new NotFoundException();
    }

    public async Task<SlaPolicyItem> CreateAsync(Guid userId, SlaPolicyRequest request, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        return await ChangeAsync(
            viewer,
            null,
            async ct =>
            {
                var policy = SlaPolicy.Create(viewer.OrganizationId, await ResolveAsync(viewer, request, null, ct));
                db.SlaPolicies.Add(policy);
                return policy.Id;
            },
            cancellationToken);
    }

    public async Task<SlaPolicyItem> ReplaceAsync(
        Guid userId, Guid id, SlaPolicyRequest request, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        return await ChangeAsync(
            viewer,
            id,
            async ct =>
            {
                var policy = await FindAsync(viewer, id, request.Version, ct);
                policy.Change(await ResolveAsync(viewer, request, id, ct));
                return id;
            },
            cancellationToken);
    }

    public async Task DeleteAsync(Guid userId, Guid id, int version, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        await db.ExecuteInTransactionAsync(
            ct => sla.ChangeRulesAsync(
                viewer.OrganizationId,
                timeProvider.GetUtcNow(),
                async () =>
                {
                    var policy = await FindAsync(viewer, id, version, ct);
                    Audit(viewer, id, (await ToItemsAsync([id], ct))[0], null);
                    db.SlaPolicies.Remove(policy);
                    return true;
                },
                ct),
            cancellationToken);
    }

    /// <param name="viewer">Who changes it.</param>
    /// <param name="existing">The policy, unless this creates one.</param>
    /// <param name="change">Returns the identifier of the policy.</param>
    /// <param name="cancellationToken">Undoes all of it.</param>
    private Task<SlaPolicyItem> ChangeAsync(
        TicketViewer viewer, Guid? existing, Func<CancellationToken, Task<Guid>> change, CancellationToken cancellationToken) =>
        db.ExecuteInTransactionAsync(
            async ct =>
            {
                SlaPolicyItem? before = null;
                var id = await sla.ChangeRulesAsync(
                    viewer.OrganizationId,
                    timeProvider.GetUtcNow(),
                    async () =>
                    {
                        // Read here, where nobody else can change it any more.
                        before = existing is { } known ? (await ToItemsAsync([known], ct)).FirstOrDefault() : null;
                        return await change(ct);
                    },
                    ct);
                var after = (await ToItemsAsync([id], ct))[0];
                Audit(viewer, id, before, after);
                await db.SaveChangesAsync(ct);
                return after;
            },
            cancellationToken);

    private void Audit(TicketViewer viewer, Guid id, SlaPolicyItem? before, SlaPolicyItem? after) => audit.Record(
        viewer.OrganizationId,
        viewer.UserId,
        before is null ? AuditActions.SlaPolicyCreated : after is null ? AuditActions.SlaPolicyDeleted : AuditActions.SlaPolicyChanged,
        new AuditSubject(AuditEntities.SlaPolicy, id, (after ?? before)!.Name),
        AuditFields.Compare(Describe(before), Describe(after)));

    private static AuditFields? Describe(SlaPolicyItem? policy)
    {
        if (policy is null)
        {
            return null;
        }

        var fields = new AuditFields()
            .Add("name", policy.Name)
            .Add("department", policy.Department?.Name)
            .Add("businessHours", policy.BusinessHours.Name)
            .Add("warningPercent", policy.WarningPercent.ToString(CultureInfo.InvariantCulture));

        foreach (var target in policy.Targets)
        {
            fields.Add($"{target.Priority} first response, minutes", target.FirstResponseMinutes?.ToString(CultureInfo.InvariantCulture));
            fields.Add($"{target.Priority} resolution, minutes", target.ResolutionMinutes?.ToString(CultureInfo.InvariantCulture));
        }

        foreach (var escalation in policy.Escalations)
        {
            fields.Add(
                "escalation",
                $"{escalation.Kind} {escalation.Trigger}: {string.Join(", ", new[] { escalation.Team?.Name, escalation.Priority?.ToString() }.OfType<string>())}");
        }

        return fields;
    }

    private async Task<SlaPolicy> FindAsync(TicketViewer viewer, Guid id, int version, CancellationToken cancellationToken)
    {
        var policy = await db.SlaPolicies
            .Include(p => p.Targets)
            .Include(p => p.Escalations)
            .SingleOrDefaultAsync(p => p.Id == id && p.OrganizationId == viewer.OrganizationId, cancellationToken)
            ?? throw new NotFoundException();
        VersionCheck.Ensure(policy.Version, version);
        return policy;
    }

    /// <summary>Changes to policies follow each other, so what is checked here still holds when it is saved.</summary>
    private async Task<SlaPolicyTerms> ResolveAsync(
        TicketViewer viewer, SlaPolicyRequest request, Guid? ownId, CancellationToken cancellationToken)
    {
        var others = db.SlaPolicies.Where(p => p.OrganizationId == viewer.OrganizationId && p.Id != ownId);
        var name = request.Name.Trim();

        if (await others.AnyAsync(p => p.Name == name, cancellationToken))
        {
            throw new RequestValidationException("name", "There is already a policy with this name.");
        }

        if (request.DepartmentId is { } departmentId && !await db.Departments.AnyAsync(
            d => d.Id == departmentId && d.OrganizationId == viewer.OrganizationId && d.IsActive, cancellationToken))
        {
            throw new RequestValidationException("departmentId", "Choose a department from the list.");
        }

        if (await others.AnyAsync(p => p.DepartmentId == request.DepartmentId, cancellationToken))
        {
            throw new RequestValidationException("departmentId", request.DepartmentId is null
                ? "There is already a policy for all other departments."
                : "This department already has a policy.");
        }

        if (!await db.BusinessHours.AnyAsync(
            h => h.Id == request.BusinessHoursId && h.OrganizationId == viewer.OrganizationId, cancellationToken))
        {
            throw new RequestValidationException("businessHoursId", "Choose business hours from the list.");
        }

        var escalations = request.Escalations ?? [];
        var teams = escalations.Select(e => e.TeamId).OfType<Guid>().Distinct().ToArray();

        if (await db.Teams.CountAsync(
            t => teams.Contains(t.Id) && t.DepartmentId == request.DepartmentId && t.IsActive, cancellationToken) != teams.Length)
        {
            throw new RequestValidationException("escalations", "Choose active teams of the policy's department.");
        }

        return new SlaPolicyTerms(
            name,
            request.DepartmentId,
            request.BusinessHoursId,
            request.WarningPercent,
            [.. request.Targets.Where(t => t.FirstResponseMinutes is not null || t.ResolutionMinutes is not null)],
            escalations);
    }

    private IQueryable<PolicyRow> Rows(IQueryable<SlaPolicy> policies) =>
        from policy in policies
        join hours in db.BusinessHours on policy.BusinessHoursId equals hours.Id
        from department in db.Departments.Where(d => d.Id == policy.DepartmentId).DefaultIfEmpty()
        select new PolicyRow { Policy = policy, Hours = hours, Department = department };

    private async Task<List<SlaPolicyItem>> ToItemsAsync(List<Guid> ids, CancellationToken cancellationToken)
    {
        var names = await Rows(db.SlaPolicies.Where(p => ids.Contains(p.Id)))
            .Select(r => new
            {
                r.Policy.Id,
                Hours = new NamedReference(r.Hours.Id, r.Hours.Name),
                Department = r.Department == null ? null : new NamedReference(r.Department.Id, r.Department.Name),
            })
            .ToDictionaryAsync(r => r.Id, cancellationToken);
        var policies = await db.SlaPolicies
            .AsNoTracking()
            .Include(p => p.Targets)
            .Include(p => p.Escalations)
            .Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);
        var teamIds = policies.Values.SelectMany(p => p.Escalations).Select(e => e.TeamId).OfType<Guid>().Distinct().ToArray();
        var teams = await db.Teams
            .Where(t => teamIds.Contains(t.Id))
            .Select(t => new { t.Id, t.Name, IsActive = t.IsActive && db.Departments.Any(d => d.Id == t.DepartmentId && d.IsActive) })
            .ToDictionaryAsync(t => t.Id, cancellationToken);

        return [.. ids.Select(id => policies[id]).Select(p => new SlaPolicyItem(
            p.Id,
            p.Name,
            names[p.Id].Department,
            names[p.Id].Hours,
            p.WarningPercent,
            [.. p.Targets.OrderBy(t => t.Priority).Select(t => new SlaTargetTerms(t.Priority, t.FirstResponseMinutes, t.ResolutionMinutes))],
            [.. p.Escalations.OrderBy(e => e.Position).Select(e =>
            {
                var team = e.TeamId is { } teamId ? teams[teamId] : null;
                return new EscalationItem(
                    e.Kind,
                    e.Trigger,
                    team is null ? null : new NamedReference(team.Id, team.Name),
                    e.Priority,
                    team is { IsActive: false } ? $"The team \"{team.Name}\" is no longer active." : null);
            })],
            p.Version,
            p.UpdatedAt))];
    }

    internal sealed class PolicyRow
    {
        public required SlaPolicy Policy { get; init; }

        public required BusinessHours Hours { get; init; }

        public Department? Department { get; init; }
    }
}
