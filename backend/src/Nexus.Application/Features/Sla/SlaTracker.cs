using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Interfaces;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;
using Nexus.Domain.Sla;

namespace Nexus.Application.Features.Sla;

/// <summary>
/// Keeps the targets of tickets in line with the tickets and the policies. Whoever changes the status,
/// priority or department of a ticket calls it before saving, in the same transaction.
/// </summary>
public sealed class SlaTracker(IApplicationDbContext db, IAutomationSql sql)
{
    /// <summary>For a ticket that is loaded or new. Leaves its version alone.</summary>
    public async Task FollowAsync(Ticket ticket, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await sql.LockRulesAsync(exclusive: false, cancellationToken);
        var tracking = await sql.LockTrackingAsync(ticket.Id, cancellationToken);

        if (ticket.DeletedAt is not null)
        {
            db.SlaTracking.RemoveRange(tracking);
            return;
        }

        var isAnswered = await AnswersTo(ticket.Id, ticket.RequesterId).AnyAsync(cancellationToken);
        var rules = await LoadRulesAsync(ticket.OrganizationId, cancellationToken);
        Apply(rules.Follow(
            new SlaSubject(ticket.Id, ticket.DepartmentId, ticket.Priority, ticket.Status, isAnswered), tracking, now), now);
    }

    /// <summary>
    /// Completes the first response when the author is not the requester. Has to come before anything that
    /// locks the ticket itself.
    /// </summary>
    public async Task AnswerAsync(Guid ticketId, Guid authorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await db.Tickets.AnyAsync(t => t.Id == ticketId && t.RequesterId == authorId, cancellationToken))
        {
            return;
        }

        await sql.LockRulesAsync(exclusive: false, cancellationToken);
        var tracking = await sql.LockTrackingAsync(ticketId, cancellationToken);
        var ticket = await db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticketId, cancellationToken);
        var rules = await LoadRulesAsync(ticket.OrganizationId, cancellationToken);
        Apply(rules.Follow(
            new SlaSubject(ticket.Id, ticket.DepartmentId, ticket.Priority, ticket.Status, IsAnswered: true), tracking, now), now);
    }

    /// <summary>
    /// Runs a change to policies or hours and brings every unfinished ticket in line with it. What tickets
    /// have used so far stays counted by the old hours. Tickets without targets get them, from now on.
    /// </summary>
    /// <remarks>
    /// Everybody who changes a ticket waits meanwhile, and there can be tens of thousands of tickets. The
    /// targets are therefore written in a few large statements, without the change tracker.
    /// </remarks>
    public async Task<T> ChangeRulesAsync<T>(
        Guid organizationId, DateTimeOffset now, Func<Task<T>> change, CancellationToken cancellationToken)
    {
        await sql.LockRulesAsync(exclusive: true, cancellationToken);
        var before = await LoadCalendarsAsync(organizationId, null, cancellationToken);
        var result = await change();
        await db.SaveChangesAsync(cancellationToken);

        var after = await LoadCalendarsAsync(organizationId, before, cancellationToken);
        var rules = new SlaRules(await PoliciesOf(organizationId).ToListAsync(cancellationToken), Calendars(after));

        var tickets = await db.Tickets
            .AsNoTracking()
            .Where(t => t.OrganizationId == organizationId && t.DeletedAt == null
                && t.Status != TicketStatus.Resolved && t.Status != TicketStatus.Closed)
            .Select(t => new SlaSubject(
                t.Id,
                t.DepartmentId,
                t.Priority,
                t.Status,
                db.TicketComments.Any(c => c.TicketId == t.Id && !c.IsInternal && c.AuthorId != t.RequesterId)))
            .ToListAsync(cancellationToken);
        var tracking = (await db.SlaTracking
            .AsNoTracking()
            .Where(s => db.Tickets.Any(t =>
                t.Id == s.TicketId && t.OrganizationId == organizationId && t.DeletedAt == null
                && t.Status != TicketStatus.Resolved && t.Status != TicketStatus.Closed))
            .ToListAsync(cancellationToken))
            .ToLookup(s => s.TicketId);

        var previous = Calendars(before);
        var changes = tickets.ConvertAll(ticket => rules.Follow(ticket, [.. tracking[ticket.TicketId]], now, previous));

        await sql.DeleteTrackingAsync([.. changes.SelectMany(c => c.Removed)], cancellationToken);
        await sql.SaveTrackingAsync([.. changes.SelectMany(c => c.Added.Concat(c.Changed))], cancellationToken);
        db.TicketHistory.AddRange(changes.SelectMany(c => c.Missed).Select(t => BreachEntry(t, now)));
        await db.SaveChangesAsync(cancellationToken);
        return result;
    }

    public async Task<SlaRules> LoadRulesAsync(Guid organizationId, CancellationToken cancellationToken) => new(
        await PoliciesOf(organizationId).ToListAsync(cancellationToken),
        Calendars(await LoadCalendarsAsync(organizationId, null, cancellationToken)));

    /// <summary>What everybody who works on the ticket can read about a missed target.</summary>
    public static TicketHistoryEntry BreachEntry(SlaTracking tracking, DateTimeOffset now) => TicketHistoryEntry.Create(
        tracking.TicketId, actorId: null, TicketAction.SlaBreached, now, Describe(tracking), isInternal: true);

    public static TicketHistoryEntry WarningEntry(SlaTracking tracking, DateTimeOffset now) => TicketHistoryEntry.Create(
        tracking.TicketId, actorId: null, TicketAction.SlaApproaching, now, Describe(tracking), isInternal: true);

    private static List<TicketChange> Describe(SlaTracking tracking) =>
    [
        new("target", null, tracking.Kind.ToString()),
        new("deadline", null, tracking.DueAt?.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)),
    ];

    /// <summary>
    /// A target found missed here is recorded like one the background job finds. It starts no escalation,
    /// because somebody is dealing with the ticket at this moment.
    /// </summary>
    private void Apply(SlaChanges changes, DateTimeOffset now)
    {
        db.SlaTracking.AddRange(changes.Added);
        db.SlaTracking.RemoveRange(changes.Removed);
        db.TicketHistory.AddRange(changes.Missed.Select(t => BreachEntry(t, now)));
    }

    private IQueryable<TicketComment> AnswersTo(Guid ticketId, Guid requesterId) =>
        db.TicketComments.Where(c => c.TicketId == ticketId && !c.IsInternal && c.AuthorId != requesterId);

    private IQueryable<SlaPolicy> PoliciesOf(Guid organizationId) =>
        db.SlaPolicies.AsNoTracking().Include(p => p.Targets).Where(p => p.OrganizationId == organizationId);

    /// <summary>
    /// Hours that have not changed keep their calendar, which is how unaffected tickets are told apart. In
    /// another time zone the same hours are other hours.
    /// </summary>
    private async Task<Dictionary<Guid, (string Version, WorkingCalendar Calendar)>> LoadCalendarsAsync(
        Guid organizationId,
        Dictionary<Guid, (string Version, WorkingCalendar Calendar)>? known,
        CancellationToken cancellationToken)
    {
        var zoneId = await db.Organizations
            .Where(o => o.Id == organizationId).Select(o => o.TimeZoneId).SingleAsync(cancellationToken);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var hours = await db.BusinessHours
            .AsNoTracking()
            .Include(h => h.Holidays)
            .Where(h => h.OrganizationId == organizationId)
            .ToListAsync(cancellationToken);

        return hours.ToDictionary(
            h => h.Id,
            h => known?.TryGetValue(h.Id, out var old) == true && old.Version == VersionOf(h) ? old : (VersionOf(h), h.ToCalendar(zone)));

        string VersionOf(BusinessHours h) => $"{zoneId}:{h.Version}";
    }

    private static Dictionary<Guid, WorkingCalendar> Calendars(Dictionary<Guid, (string Version, WorkingCalendar Calendar)> hours) =>
        hours.ToDictionary(h => h.Key, h => h.Value.Calendar);
}
