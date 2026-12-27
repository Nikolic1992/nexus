using System.Globalization;
using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Common;
using Nexus.Application.Features.Audit;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Exceptions;
using Nexus.Domain.Sla;

namespace Nexus.Application.Features.Sla;

/// <param name="Periods">In local time of the organisation. One that ends at or before its start ends on the next day.</param>
/// <param name="PolicyCount">How many policies are measured in these hours. While there are any, they cannot be deleted.</param>
public sealed record BusinessHoursItem(
    Guid Id,
    string Name,
    string TimeZone,
    IReadOnlyList<WorkingPeriod> Periods,
    IReadOnlyList<HolidayItem> Holidays,
    int PolicyCount,
    int Version,
    DateTimeOffset UpdatedAt);

public sealed record HolidayItem(Guid Id, DateOnly Date, string Name);

/// <param name="Version">The version the change is based on. Not used when creating.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BusinessHoursRequest(string Name, IReadOnlyList<WorkingPeriod> Periods, int Version = 0);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HolidayRequest(DateOnly? Date, string Name, int Version);

public sealed record BusinessHoursQuery : ManagedListQuery;

internal sealed class BusinessHoursQueryValidator : AbstractValidator<BusinessHoursQuery>
{
    public BusinessHoursQueryValidator() => this.Managed(BusinessHoursHandler.Sorting);
}

internal sealed class BusinessHoursRequestValidator : AbstractValidator<BusinessHoursRequest>
{
    public BusinessHoursRequestValidator()
    {
        RuleFor(r => r.Name).SingleLine(BusinessHours.NameMaxLength, "Enter a name.");
        RuleFor(r => r.Periods)
            .Cascade(CascadeMode.Stop)
            .Must(periods => periods is { Count: > 0 }).WithMessage("Choose at least one working day.")
            .Must(periods => periods.Count <= BusinessHours.MaxPeriods).WithMessage($"Use {BusinessHours.MaxPeriods} periods or fewer.")
            .Must(periods => periods.All(p => p is not null && Enum.IsDefined(p.Day))).WithMessage("Unknown day.");
    }
}

internal sealed class HolidayRequestValidator : AbstractValidator<HolidayRequest>
{
    public HolidayRequestValidator()
    {
        RuleFor(r => r.Name).SingleLine(BusinessHoliday.NameMaxLength, "Enter a name.");
        RuleFor(r => r.Date).NotNull().WithMessage("Choose a day.").SensibleDate();
    }
}

public sealed class BusinessHoursHandler(
    IApplicationDbContext db, TicketViewerReader viewers, SlaTracker sla, AuditTrail audit, TimeProvider timeProvider)
{
    internal static readonly SortMap<BusinessHours> Sorting = new SortMap<BusinessHours>()
        .Add("name", h => h.Name)
        .Add("updatedAt", h => h.UpdatedAt);

    public async Task<PagedResult<BusinessHoursItem>> ListAsync(
        Guid userId, BusinessHoursQuery query, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var hours = db.BusinessHours.AsNoTracking().Where(h => h.OrganizationId == viewer.OrganizationId);
        var page = await Sorting.Apply(hours, query.Sort, "name")
            .ThenBy(h => h.Id)
            .TakePage(query)
            .Include(h => h.Holidays)
            .ToListAsync(cancellationToken);

        return new PagedResult<BusinessHoursItem>(
            await ToItemsAsync(viewer, page, cancellationToken), query.Page, query.PageSize, await hours.CountAsync(cancellationToken));
    }

    public async Task<BusinessHoursItem> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);
        var hours = await db.BusinessHours
            .AsNoTracking()
            .Include(h => h.Holidays)
            .SingleOrDefaultAsync(h => h.Id == id && h.OrganizationId == viewer.OrganizationId, cancellationToken)
            ?? throw new NotFoundException();
        return (await ToItemsAsync(viewer, [hours], cancellationToken))[0];
    }

    public async Task<BusinessHoursItem> CreateAsync(
        Guid userId, BusinessHoursRequest request, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        return await db.ExecuteInTransactionAsync(
            ct => sla.ChangeRulesAsync(
                viewer.OrganizationId,
                timeProvider.GetUtcNow(),
                async () =>
                {
                    await EnsureNameIsFreeAsync(viewer, request.Name, null, ct);
                    var hours = BusinessHours.Create(viewer.OrganizationId, request.Name, request.Periods);
                    db.BusinessHours.Add(hours);
                    Audit(viewer, AuditActions.BusinessHoursCreated, hours, null, Describe(hours));
                    return await SaveAsync(viewer, hours, ct);
                },
                ct),
            cancellationToken);
    }

    public Task<BusinessHoursItem> ReplaceAsync(
        Guid userId, Guid id, BusinessHoursRequest request, CancellationToken cancellationToken) =>
        ChangeAsync(
            userId,
            id,
            request.Version,
            async (viewer, hours, ct) =>
            {
                await EnsureNameIsFreeAsync(viewer, request.Name, id, ct);
                hours.Change(request.Name, request.Periods);
            },
            cancellationToken);

    public Task<BusinessHoursItem> AddHolidayAsync(
        Guid userId, Guid id, HolidayRequest request, CancellationToken cancellationToken) =>
        ChangeAsync(
            userId,
            id,
            request.Version,
            (_, hours, _) =>
            {
                if (hours.Holidays.Any(h => h.Date == request.Date))
                {
                    throw new RequestValidationException("date", "There is already a holiday on this day.");
                }

                hours.AddHoliday(request.Date!.Value, request.Name);
                return Task.CompletedTask;
            },
            cancellationToken);

    public Task<BusinessHoursItem> RemoveHolidayAsync(
        Guid userId, Guid id, Guid holidayId, int version, CancellationToken cancellationToken) =>
        ChangeAsync(
            userId,
            id,
            version,
            (_, hours, _) => hours.RemoveHoliday(holidayId) ? Task.CompletedTask : throw new NotFoundException(),
            cancellationToken);

    public async Task DeleteAsync(Guid userId, Guid id, int version, CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        await db.ExecuteInTransactionAsync(
            ct => sla.ChangeRulesAsync(
                viewer.OrganizationId,
                timeProvider.GetUtcNow(),
                async () =>
                {
                    var hours = await FindAsync(viewer, id, version, ct);

                    if (await db.SlaPolicies.AnyAsync(p => p.BusinessHoursId == id, ct))
                    {
                        throw new DomainException(
                            "business_hours.in_use", "A policy is measured in these hours. Give it other hours first.");
                    }

                    Audit(viewer, AuditActions.BusinessHoursDeleted, hours, Describe(hours), null);
                    db.BusinessHours.Remove(hours);
                    return true;
                },
                ct),
            cancellationToken);
    }

    private async Task<BusinessHoursItem> ChangeAsync(
        Guid userId,
        Guid id,
        int version,
        Func<TicketViewer, BusinessHours, CancellationToken, Task> change,
        CancellationToken cancellationToken)
    {
        var viewer = await viewers.GetAsync(userId, cancellationToken);

        return await db.ExecuteInTransactionAsync(
            ct => sla.ChangeRulesAsync(
                viewer.OrganizationId,
                timeProvider.GetUtcNow(),
                async () =>
                {
                    var hours = await FindAsync(viewer, id, version, ct);
                    var before = Describe(hours);
                    await change(viewer, hours, ct);
                    Audit(viewer, AuditActions.BusinessHoursChanged, hours, before, Describe(hours));
                    return await SaveAsync(viewer, hours, ct);
                },
                ct),
            cancellationToken);
    }

    private void Audit(TicketViewer viewer, string action, BusinessHours hours, AuditFields? before, AuditFields? after) =>
        audit.Record(
            viewer.OrganizationId, viewer.UserId, action, new AuditSubject(AuditEntities.BusinessHours, hours.Id, hours.Name),
            AuditFields.Compare(before, after));

    private static AuditFields Describe(BusinessHours hours)
    {
        var fields = new AuditFields().Add("name", hours.Name);

        foreach (var period in hours.Periods)
        {
            fields.Add("period", string.Create(CultureInfo.InvariantCulture, $"{period.Day} {period.OpensAt:HH\\:mm} to {period.ClosesAt:HH\\:mm}"));
        }

        foreach (var holiday in hours.Holidays)
        {
            fields.Add("holiday", string.Create(CultureInfo.InvariantCulture, $"{holiday.Date:yyyy-MM-dd} {holiday.Name}"));
        }

        return fields;
    }

    private async Task<BusinessHours> FindAsync(TicketViewer viewer, Guid id, int version, CancellationToken cancellationToken)
    {
        var hours = await db.BusinessHours
            .Include(h => h.Holidays)
            .SingleOrDefaultAsync(h => h.Id == id && h.OrganizationId == viewer.OrganizationId, cancellationToken)
            ?? throw new NotFoundException();
        VersionCheck.Ensure(hours.Version, version);
        return hours;
    }

    /// <summary>Changes to hours and policies follow each other, so nobody can take the name in between.</summary>
    private async Task EnsureNameIsFreeAsync(TicketViewer viewer, string name, Guid? ownId, CancellationToken cancellationToken)
    {
        var trimmed = name.Trim();

        if (await db.BusinessHours.AnyAsync(
            h => h.OrganizationId == viewer.OrganizationId && h.Name == trimmed && h.Id != ownId, cancellationToken))
        {
            throw new RequestValidationException("name", "There are already business hours with this name.");
        }
    }

    private async Task<BusinessHoursItem> SaveAsync(TicketViewer viewer, BusinessHours hours, CancellationToken cancellationToken)
    {
        await db.SaveChangesAsync(cancellationToken);
        return (await ToItemsAsync(viewer, [hours], cancellationToken))[0];
    }

    private async Task<List<BusinessHoursItem>> ToItemsAsync(
        TicketViewer viewer, List<BusinessHours> page, CancellationToken cancellationToken)
    {
        var ids = page.Select(h => h.Id).ToArray();
        var policies = await db.SlaPolicies
            .Where(p => ids.Contains(p.BusinessHoursId))
            .GroupBy(p => p.BusinessHoursId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);

        return [.. page.Select(h => new BusinessHoursItem(
            h.Id,
            h.Name,
            viewer.TimeZone.Id,
            h.Periods,
            [.. h.Holidays.OrderBy(x => x.Date).Select(x => new HolidayItem(x.Id, x.Date, x.Name))],
            policies.GetValueOrDefault(h.Id),
            h.Version,
            h.UpdatedAt))];
    }
}

internal static class VersionCheck
{
    /// <summary>
    /// Refuses a change that was based on an older version. Two that both pass are told apart by the
    /// concurrency token when they save.
    /// </summary>
    public static void Ensure(int current, int sent)
    {
        if (current != sent)
        {
            throw new DbUpdateConcurrencyException($"Version {sent} was sent, but the record is at {current}.");
        }
    }
}
