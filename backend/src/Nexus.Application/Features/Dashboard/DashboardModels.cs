using Nexus.Application.Features.Tickets;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;

namespace Nexus.Application.Features.Dashboard;

/// <summary>The days a report covers, both included, in the organisation's time zone.</summary>
/// <param name="Today">The organisation's date, which may differ from the one where the reader is.</param>
public sealed record PeriodInfo(DateOnly From, DateOnly To, DateOnly Today, string TimeZone)
{
    internal static PeriodInfo Of(DashboardPeriod period) =>
        new(period.From, period.To, period.Today, period.TimeZone.Id);
}

/// <param name="Previous">The same for the days before. See <see cref="DashboardPeriod.PreviousEnd"/>.</param>
public sealed record ComparedCount(int Current, int Previous);

/// <param name="Current">From creation to resolution, in minutes. Null when nothing was resolved.</param>
/// <param name="Previous">The same for the days before.</param>
public sealed record ComparedDuration(double? Current, double? Previous);

/// <param name="Met">Targets completed in time, by the day they were completed.</param>
/// <param name="Missed">Targets whose deadline passed first, by the day of the deadline.</param>
public sealed record SlaCount(int Met, int Missed);

public sealed record ComparedCompliance(SlaCount Current, SlaCount Previous);

/// <param name="Created">Tickets opened in the period.</param>
/// <param name="Resolved">Tickets whose present resolution falls into the period.</param>
/// <param name="AverageResolutionMinutes">Of the resolved tickets.</param>
/// <param name="SlaCompliance">
/// Targets that were decided in the period. Null for people who work in no department.
/// </param>
/// <param name="Open">Tickets that are neither resolved nor closed now, whenever they were opened.</param>
/// <param name="Unassigned">Open tickets without an assignee.</param>
/// <param name="Overdue">Open tickets whose due date has passed.</param>
/// <param name="SlaBreached">Open tickets with a missed target that is still to be met. Null like the compliance.</param>
/// <param name="CalculatedAt">Reports are cached for a minute.</param>
public sealed record DashboardSummary(
    PeriodInfo Period,
    ComparedCount Created,
    ComparedCount Resolved,
    ComparedDuration AverageResolutionMinutes,
    ComparedCompliance? SlaCompliance,
    int Open,
    int Unassigned,
    int Overdue,
    int? SlaBreached,
    DateTimeOffset CalculatedAt);

/// <param name="From">First day of this step.</param>
/// <param name="To">Last day of this step, included.</param>
/// <param name="StartsAt">Tells apart the hours of a single day.</param>
/// <param name="AverageResolutionMinutes">Of the tickets resolved in this step. Null when there are none.</param>
public sealed record TrendPoint(
    DateOnly From, DateOnly To, DateTimeOffset StartsAt, int Created, int Resolved, double? AverageResolutionMinutes);

public sealed record DashboardTrends(
    PeriodInfo Period, BucketSize BucketSize, IReadOnlyList<TrendPoint> Points, DateTimeOffset CalculatedAt);

public sealed record StatusCount(TicketStatus Status, int Count);

public sealed record PriorityCount(TicketPriority Priority, int Count);

public sealed record DepartmentCount(NamedReference Department, int Count);

/// <summary>
/// The tickets opened in the period, divided by what they are now. Each list adds up to the total.
/// </summary>
/// <param name="Statuses">All of them, also those without tickets.</param>
/// <param name="Priorities">All of them, also those without tickets.</param>
/// <param name="Departments">Those with tickets, largest first.</param>
public sealed record DashboardBreakdowns(
    PeriodInfo Period,
    int Total,
    IReadOnlyList<StatusCount> Statuses,
    IReadOnlyList<PriorityCount> Priorities,
    IReadOnlyList<DepartmentCount> Departments,
    DateTimeOffset CalculatedAt);

/// <param name="Team">Null for the tickets of the department that no team has.</param>
/// <param name="Urgent">Open tickets of high or critical priority.</param>
public sealed record TeamWorkload(
    NamedReference Department, NamedReference? Team, int Open, int Unassigned, int Overdue, int Urgent);

public sealed record DashboardWorkload(IReadOnlyList<TeamWorkload> Teams, DateTimeOffset CalculatedAt);

/// <param name="Resolved">Tickets the agent owned at the moment of the resolution that stands today.</param>
/// <param name="Open">Open tickets assigned to the agent now, whatever the period.</param>
public sealed record AgentPerformance(PersonReference Agent, int Resolved, double? AverageResolutionMinutes, int Open);

/// <param name="DepartmentIds">The departments this is about. Empty for the whole organisation.</param>
/// <param name="AgentCount">How many agents there are in total. Only the first are listed.</param>
public sealed record DashboardPerformance(
    PeriodInfo Period,
    IReadOnlyList<Guid> DepartmentIds,
    int AgentCount,
    IReadOnlyList<AgentPerformance> Agents,
    DateTimeOffset CalculatedAt);

public sealed record ActivityTicket(Guid Id, string Number, string Subject);

/// <param name="Actor">Null for what NEXUS did by itself.</param>
public sealed record DashboardActivityItem(
    Guid Id,
    ActivityTicket Ticket,
    PersonReference? Actor,
    TicketAction Action,
    bool IsInternal,
    IReadOnlyList<TicketChange> Changes,
    DateTimeOffset OccurredAt);
