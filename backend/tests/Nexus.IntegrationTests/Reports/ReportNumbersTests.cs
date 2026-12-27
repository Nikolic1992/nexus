using System.Net;
using Nexus.Application.Features.Dashboard;
using Nexus.Application.Features.Reports;
using Nexus.Application.Identity;
using Nexus.IntegrationTests.Dashboard;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Tickets;
using Npgsql;

namespace Nexus.IntegrationTests.Reports;

/// <summary>
/// Compares the reports with SQL that shares no code with the application, and with the dashboard where both
/// show the same thing.
/// </summary>
public sealed class ReportNumbersTests(DemoOrganization demo, NexusApiFactory factory)
{
    private const string Local = "AT TIME ZONE 'Europe/Belgrade'";
    private const string Today = $"(now() {Local})::date";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static string Handled(string person) => person == "manager"
        ? """
          t.deleted_at IS NULL AND t.department_id IN (SELECT x.department_id FROM nexus.teams x
              JOIN nexus.team_members m ON m.team_id = x.id JOIN nexus.users u ON u.id = m.user_id WHERE u.email = 'manager@nexus.example')
          """
        : "t.deleted_at IS NULL";

    [Theory]
    [InlineData("admin", ReportGrouping.Department, "department_id")]
    [InlineData("admin", ReportGrouping.Team, "team_id")]
    [InlineData("admin", ReportGrouping.Category, "category_id")]
    [InlineData("manager", ReportGrouping.Team, "team_id")]
    [InlineData("manager", ReportGrouping.Category, "category_id")]
    public async Task Every_row_matches_the_database(string person, ReportGrouping groupBy, string column)
    {
        using var browser = await SignInAsync(person);
        var report = await browser.GetAsync<ServiceReport>($"/api/v1/reports/service?groupBy={groupBy}&range=Last90Days&pageSize=100");
        var expected = await RowsAsync(
            $"""
            SELECT t.{column}::text,
                count(*) FILTER (WHERE (t.created_at {Local})::date BETWEEN {Today} - 89 AND {Today}),
                count(*) FILTER (WHERE (t.resolved_at {Local})::date BETWEEN {Today} - 89 AND {Today}),
                count(*) FILTER (WHERE t.status NOT IN ('Resolved', 'Closed')),
                coalesce(sum((SELECT count(*) FROM nexus.sla_tracking s WHERE s.ticket_id = t.id AND s.kind = 'Resolution' AND s.breached_at IS NULL
                    AND (s.completed_at {Local})::date BETWEEN {Today} - 89 AND {Today})), 0)::bigint,
                coalesce(sum((SELECT count(*) FROM nexus.sla_tracking s WHERE s.ticket_id = t.id AND s.kind = 'FirstResponse'
                    AND (s.breached_at IS NOT NULL OR (s.completed_at IS NULL AND s.due_at <= now()))
                    AND (s.due_at {Local})::date BETWEEN {Today} - 89 AND {Today})), 0)::bigint
            FROM nexus.tickets t WHERE {Handled(person)} GROUP BY t.{column}
            """);

        Assert.NotEmpty(expected);
        Assert.Equal(report.Rows.Items.Count, report.Rows.TotalCount);
        Assert.Equal(
            expected.Where(r => r.Skip(1).Any(v => (long)v! > 0)).Select(r => string.Join('|', r)).Order(StringComparer.Ordinal),
            report.Rows.Items
                .Select(r => string.Join('|', r.Group?.Id.ToString() ?? "", r.Created, r.Resolved, r.Open, r.Resolution.Met, r.FirstResponse.Missed))
                .Order(StringComparer.Ordinal));
        Assert.Equal(report.Rows.Items.Sum(r => r.Created), report.Totals.Created);
    }

    [Fact]
    public async Task What_the_dashboard_shows_as_well_is_the_same_there()
    {
        using var browser = await SignInAsync("admin");
        const string range = "range=Last90Days";
        var summary = await browser.GetAsync<DashboardSummary>($"/api/v1/dashboard/summary?{range}");
        var service = await browser.GetAsync<ServiceReport>($"/api/v1/reports/service?{range}&groupBy=Team");
        var trends = await browser.GetAsync<TrendReport>($"/api/v1/reports/trends?{range}");
        var performance = await browser.GetAsync<DashboardPerformance>($"/api/v1/dashboard/performance?{range}");
        var agents = await browser.GetAsync<AgentReport>($"/api/v1/reports/agents?{range}&pageSize=10");

        Assert.Equal(
            (summary.Created.Current, summary.Resolved.Current, summary.Open),
            (service.Totals.Created, service.Totals.Resolved, service.Totals.Open));
        Assert.Equal(summary.AverageResolutionMinutes.Current!.Value, service.Totals.AverageResolutionMinutes!.Value, tolerance: 0.01);
        Assert.Equal(summary.SlaCompliance!.Current, new SlaCount(
            service.Totals.FirstResponse.Met + service.Totals.Resolution.Met, service.Totals.FirstResponse.Missed + service.Totals.Resolution.Missed));
        Assert.Equal(summary.SlaCompliance.Current, new SlaCount(trends.Points.Sum(p => p.Sla.Met), trends.Points.Sum(p => p.Sla.Missed)));
        Assert.Equal((summary.Created.Current, summary.Resolved.Current), (trends.Points.Sum(p => p.Created), trends.Points.Sum(p => p.Resolved)));
        // The last step ends now, and what is left then is what is open.
        Assert.Equal(summary.Open, trends.Points[^1].Backlog);
        Assert.Equal(performance.AgentCount, agents.Rows.TotalCount);
        Assert.Equal(performance.Agents, agents.Rows.Items);
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("manager")]
    public async Task The_backlog_of_each_day_is_what_was_open_at_its_end(string person)
    {
        using var browser = await SignInAsync(person);
        var trends = await browser.GetAsync<TrendReport>("/api/v1/reports/trends?range=Last30Days");
        var expected = await RowsAsync(
            $"""
            SELECT day::text, (SELECT count(*) FROM nexus.tickets t WHERE {Handled(person)}
                AND (t.created_at {Local})::date <= day AND (t.resolved_at IS NULL OR (t.resolved_at {Local})::date > day))
            FROM (SELECT ({Today} - 29 + i)::date AS day FROM generate_series(0, 29) i) days ORDER BY day
            """);

        Assert.Equal(expected.Select(r => $"{r[0]} {r[1]}"), trends.Points.Select(p => $"{p.To:yyyy-MM-dd} {p.Backlog}"));
    }

    [Fact]
    public async Task Pages_are_cut_from_the_sorted_whole()
    {
        using var browser = await SignInAsync("admin");
        const string path = "/api/v1/reports/service?groupBy=Category&range=Last90Days";
        var whole = await browser.GetAsync<ServiceReport>($"{path}&sort=-open,name&pageSize=100");
        var second = await browser.GetAsync<ServiceReport>($"{path}&sort=-open,name&pageSize=3&page=2");

        Assert.Equal(whole.Rows.Items.Skip(3).Take(3), second.Rows.Items);
        Assert.Equal((whole.Rows.TotalCount, whole.Totals), (second.Rows.TotalCount, second.Totals));
        Assert.Equal(whole.Rows.Items.Select(r => r.Open).OrderDescending(), whole.Rows.Items.Select(r => r.Open));

        foreach (var sort in new[] { "name", "-created", "resolved", "averageResolution", "-firstResponse", "resolution" })
        {
            Assert.Equal(whole.Rows.TotalCount, (await browser.GetAsync<ServiceReport>($"{path}&sort={sort}")).Rows.TotalCount);
        }

        foreach (var wrong in new[] { "&sort=password", "&range=Custom", "&pageSize=1000", "&department=IT", "&groupBy=Agent" })
        {
            var status = await browser.StatusOfAsync(wrong.StartsWith("&groupBy", StringComparison.Ordinal)
                ? "/api/v1/reports/service?groupBy=Agent"
                : wrong == "&range=Custom" ? "/api/v1/reports/service?range=Custom" : path + wrong);
            Assert.True(status == HttpStatusCode.BadRequest, $"{wrong}: {status}");
        }
    }

    /// <summary>Both the permission and the tickets decide: a manager of nothing sees zeros, and an agent nothing.</summary>
    [Fact]
    public async Task Reports_are_for_those_who_may_read_them_about_what_they_handle()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var manager = await world.AddAsync(Roles.Manager, world.Desk);
        var outsider = await world.AddAsync(Roles.Manager);
        await requester.OpenAsync(world.It);
        await requester.OpenAsync(world.Hr);
        // Their own request to another department is not part of their work.
        await manager.OpenAsync(world.Hr);

        foreach (var path in new[] { "/api/v1/reports/service", "/api/v1/reports/agents", "/api/v1/reports/trends" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, await requester.Browser.StatusOfAsync(path));
            Assert.Equal(HttpStatusCode.Forbidden, await agent.Browser.StatusOfAsync(path));
        }

        var report = await manager.Browser.GetAsync<ServiceReport>("/api/v1/reports/service");
        Assert.Equal([world.It.Id], report.Rows.Items.Select(r => r.Group!.Id));
        Assert.Equal((1, 1), (report.Totals.Created, report.Totals.Open));
        Assert.Empty((await outsider.Browser.GetAsync<ServiceReport>("/api/v1/reports/service")).Rows.Items);
        Assert.Equal(0, (await outsider.Browser.GetAsync<TrendReport>("/api/v1/reports/trends")).Points[^1].Backlog);
    }

    private async Task<BrowserClient> SignInAsync(string name)
    {
        var browser = new BrowserClient(demo.Host);
        await browser.LoginAsync($"{name}@nexus.example");
        return browser;
    }

    private async Task<List<object?[]>> RowsAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(demo.Host.DatabaseConnectionString);
        await connection.OpenAsync(Cancellation);
#pragma warning disable CA2100 // Written by this class; nothing in it comes from outside.
        await using var command = new NpgsqlCommand(sql, connection);
#pragma warning restore CA2100
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        var rows = new List<object?[]>();

        while (await reader.ReadAsync(Cancellation))
        {
            var row = new object[reader.FieldCount];
            reader.GetValues(row);
            rows.Add([.. row.Select(v => v is DBNull ? "" : v)]);
        }

        return rows;
    }
}
