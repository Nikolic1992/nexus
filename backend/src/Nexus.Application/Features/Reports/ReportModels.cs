using FluentValidation;
using Nexus.Application.Common;
using Nexus.Application.Features.Dashboard;
using Nexus.Application.Features.Tickets;

namespace Nexus.Application.Features.Reports;

public enum ReportGrouping
{
    Department,
    Team,
    Category,
}

/// <summary>
/// The work of one department, team or category, by where the tickets are now. Each number is defined as on
/// the dashboard (docs/dashboard-metrics.md).
/// </summary>
/// <param name="Group">Null for tickets without a team or a category.</param>
/// <param name="Department">The department of a team or category. Null when the groups are departments.</param>
/// <param name="Open">Now, whatever the period.</param>
public sealed record ServiceReportRow(
    NamedReference? Group,
    string? Department,
    int Created,
    int Resolved,
    double? AverageResolutionMinutes,
    SlaCount FirstResponse,
    SlaCount Resolution,
    int Open);

/// <param name="Totals">Of all rows, not only of this page.</param>
public sealed record ServiceReport(
    PeriodInfo Period,
    ReportGrouping GroupBy,
    ServiceReportRow Totals,
    PagedResult<ServiceReportRow> Rows,
    DateTimeOffset CalculatedAt);

public sealed record AgentReport(PeriodInfo Period, PagedResult<AgentPerformance> Rows, DateTimeOffset CalculatedAt);

/// <param name="Backlog">Unfinished tickets at the end of this step.</param>
/// <param name="Sla">Targets of both kinds that were decided in this step.</param>
public sealed record TrendReportPoint(
    DateOnly From, DateOnly To, DateTimeOffset StartsAt, int Created, int Resolved, int Backlog, SlaCount Sla);

public sealed record TrendReport(
    PeriodInfo Period, BucketSize BucketSize, IReadOnlyList<TrendReportPoint> Points, DateTimeOffset CalculatedAt);

/// <summary>A period and a page. Sort fields differ between the reports.</summary>
public abstract record ReportQuery : DashboardQuery, IPagedQuery
{
    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 25;

    /// <summary>For example "-resolved". A minus sign means descending.</summary>
    public string? Sort { get; init; }
}

public sealed record ServiceReportQuery : ReportQuery
{
    public ReportGrouping GroupBy { get; init; }
}

public sealed record AgentReportQuery : ReportQuery;

internal sealed class ServiceReportQueryValidator : AbstractValidator<ServiceReportQuery>
{
    public ServiceReportQueryValidator()
    {
        Include(new DashboardQueryValidator());
        this.Paged();
        this.Sorted(ServiceReportHandler.Sorting);
        RuleFor(q => q.GroupBy).IsInEnum().WithMessage("Unknown grouping.");
    }
}

internal sealed class AgentReportQueryValidator : AbstractValidator<AgentReportQuery>
{
    public AgentReportQueryValidator()
    {
        Include(new DashboardQueryValidator());
        this.Paged();
        this.Sorted(AgentReportHandler.Sorting);
    }
}

internal static class ReportRules
{
    public static void Sorted<TQuery, TRow>(this AbstractValidator<TQuery> validator, SortMap<TRow> fields)
        where TQuery : ReportQuery =>
        validator.RuleFor(q => q.Sort)
            .Must(fields.IsValid).WithMessage($"Sort by up to three of: {string.Join(", ", fields.Names)}.");

    /// <summary>A report is calculated as a whole and kept for a minute. Its pages are cut from that.</summary>
    public static PagedResult<TRow> PageOf<TRow>(this IOrderedQueryable<TRow> rows, ReportQuery query, int count) =>
        new([.. rows.TakePage(query)], query.Page, query.PageSize, count);
}
