using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Nexus.Application.Common;
using Nexus.Application.Features.Dashboard;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Infrastructure.Persistence;
using Nexus.IntegrationTests.Dashboard;
using Nexus.IntegrationTests.Infrastructure;
using Npgsql;

[assembly: AssemblyFixture(typeof(DemoOrganization))]

namespace Nexus.IntegrationTests.Dashboard;

/// <summary>A database of its own with the demonstration data, which these tests only read.</summary>
public sealed class DemoOrganization : IAsyncLifetime
{
    public NexusApiFactory Host { get; } = new();

    public async ValueTask InitializeAsync()
    {
        await Host.InitializeAsync();
        await using var scope = Host.Services.CreateAsyncScope();
        await ActivatorUtilities
            .CreateInstance<DatabaseSeeder>(scope.ServiceProvider, Options.Create(new SeedOptions { DemoPassword = BrowserClient.Password }))
            .SeedAsync(CancellationToken.None);
    }

    public ValueTask DisposeAsync() => Host.DisposeAsync();
}

/// <summary>
/// Compares every number with SQL that shares no code with the application: neither its visibility filter,
/// nor its day boundaries, nor its definitions.
/// </summary>
public sealed class DashboardNumbersTests(DemoOrganization demo)
{
    private const string Unfinished = "t.status NOT IN ('Resolved', 'Closed')";
    private const string UnfinishedFilter =
        "status=New&status=Open&status=Reopened&status=InProgress&status=PendingCustomer&status=PendingInternal";

    /// <summary>The local date of a column.</summary>
    private const string Local = "AT TIME ZONE 'Europe/Belgrade'";

    private const string Today = $"(now() {Local})::date";

    private static readonly string[] Everyone =
        ["superadmin", "admin", "manager", "agent", "requester", "ingrid.solberg", "owen.clarke"];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public static TheoryData<string, string, int, int> PeopleAndRanges
    {
        get
        {
            var data = new TheoryData<string, string, int, int>();

            foreach (var person in Everyone)
            {
                data.Add(person, "range=Today", 0, 1);
                data.Add(person, "range=Last7Days", 6, 7);
                data.Add(person, "", 29, 30);
                data.Add(person, "range=Last90Days", 89, 90);
                data.Add(person, "custom", 25, 14);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(PeopleAndRanges))]
    public async Task Every_number_about_a_period_matches_the_database_and_the_ticket_list(
        string person, string range, int daysBack, int days)
    {
        using var browser = await SignInAsync(person);
        var visible = VisibleTo(person);
        var first = $"({Today} - {daysBack})";
        var last = $"({first} + {days - 1})";
        var from = await ScalarAsync<DateOnly>($"SELECT {first}");
        var to = await ScalarAsync<DateOnly>($"SELECT {last}");
        var query = range == "custom" ? $"range=Custom&from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}" : range;
        var created = $"(t.created_at {Local})::date BETWEEN {first} AND {last}";
        var resolved = $"(t.resolved_at {Local})::date BETWEEN {first} AND {last}";
        var createdFilter = $"createdFrom={from:yyyy-MM-dd}&createdTo={to:yyyy-MM-dd}";

        var summary = await browser.GetAsync<DashboardSummary>($"/api/v1/dashboard/summary?{query}");
        Assert.Equal((from, to, "Europe/Belgrade"), (summary.Period.From, summary.Period.To, summary.Period.TimeZone));
        Assert.Equal(await CountAsync($"{visible} AND {created}"), summary.Created.Current);
        Assert.Equal(await CountAsync($"{visible} AND {resolved}"), summary.Resolved.Current);
        await AssertMinutesAsync($"{visible} AND {resolved}", summary.AverageResolutionMinutes.Current);

        // The same days before, up to the same time of day while the period is still running.
        var before = $"BETWEEN {first} - {days} AND {last} - {days}";
        var elapsed = $"<= (now() {Local}) - interval '{days} days'";
        Assert.Equal(
            await CountAsync($"{visible} AND (t.created_at {Local})::date {before} AND (t.created_at {Local}) {elapsed}"),
            summary.Created.Previous);
        var resolvedBefore = $"{visible} AND (t.resolved_at {Local})::date {before} AND (t.resolved_at {Local}) {elapsed}";
        Assert.Equal(await CountAsync(resolvedBefore), summary.Resolved.Previous);
        await AssertMinutesAsync(resolvedBefore, summary.AverageResolutionMinutes.Previous);

        // What is open now does not depend on the period.
        Assert.Equal(await CountAsync($"{visible} AND {Unfinished}"), summary.Open);
        Assert.Equal(await CountAsync($"{visible} AND {Unfinished} AND t.assignee_id IS NULL"), summary.Unassigned);
        Assert.Equal(await CountAsync($"{visible} AND {Unfinished} AND t.due_at < now()"), summary.Overdue);

        // Targets are for the people who handle the ticket. A missed one belongs to the day of its deadline.
        var handled = $"t.deleted_at IS NULL AND t.department_id IN ({DepartmentsOf(person)})";

        if (person is "requester" or "owen.clarke")
        {
            Assert.Null(summary.SlaCompliance);
            Assert.Null(summary.SlaBreached);
            Assert.Equal(0, await ListedAsync(browser, "sla=Breached&sla=AtRisk&sla=OnTrack&sla=Paused"));
        }
        else
        {
            var met = ("s.completed_at", "s.breached_at IS NULL");
            var missed = ("s.due_at", "(s.breached_at IS NOT NULL OR (s.completed_at IS NULL AND s.due_at <= now()))");
            string During((string Column, string Condition) target) =>
                $"{target.Condition} AND ({target.Column} {Local})::date BETWEEN {first} AND {last}";
            string Earlier((string Column, string Condition) target) =>
                $"{target.Condition} AND ({target.Column} {Local})::date {before} AND ({target.Column} {Local}) {elapsed}";
            Task<long> TargetsAsync(string condition) => ScalarAsync<long>(
                $"SELECT count(*) FROM nexus.sla_tracking s JOIN nexus.tickets t ON t.id = s.ticket_id WHERE {handled} AND {condition}");

            Assert.Equal(
                (await TargetsAsync(During(met)), await TargetsAsync(During(missed)),
                    await TargetsAsync(Earlier(met)), await TargetsAsync(Earlier(missed))),
                ((long)summary.SlaCompliance!.Current.Met, (long)summary.SlaCompliance.Current.Missed,
                    (long)summary.SlaCompliance.Previous.Met, (long)summary.SlaCompliance.Previous.Missed));

            var breached = "EXISTS (SELECT 1 FROM nexus.sla_tracking s WHERE s.ticket_id = t.id AND s.completed_at IS NULL AND s.due_at <= now())";
            Assert.Equal(await CountAsync($"{handled} AND {breached}"), summary.SlaBreached);
            Assert.Equal(summary.SlaBreached, await ListedAsync(browser, "sla=Breached"));
        }

        Assert.Equal(summary.Created.Current, await ListedAsync(browser, createdFilter));
        Assert.Equal(summary.Resolved.Current, await ListedAsync(browser, $"resolvedFrom={from:yyyy-MM-dd}&resolvedTo={to:yyyy-MM-dd}"));
        Assert.Equal(summary.Open, await ListedAsync(browser, UnfinishedFilter));
        Assert.Equal(summary.Unassigned, await ListedAsync(browser, $"{UnfinishedFilter}&assignee=none"));
        Assert.Equal(summary.Overdue, await ListedAsync(browser, "overdue=true"));

        var breakdowns = await browser.GetAsync<DashboardBreakdowns>($"/api/v1/dashboard/breakdowns?{query}");
        Assert.Equal(summary.Created.Current, breakdowns.Total);
        Assert.Equal(breakdowns.Total, breakdowns.Statuses.Sum(s => s.Count));
        Assert.Equal(breakdowns.Total, breakdowns.Priorities.Sum(p => p.Count));
        Assert.Equal(breakdowns.Total, breakdowns.Departments.Sum(d => d.Count));
        Assert.Equal(8, breakdowns.Statuses.Count);
        Assert.Equal(4, breakdowns.Priorities.Count);
        Assert.Equal(
            await RowsAsync($"SELECT t.status || ' ' || count(*) FROM nexus.tickets t WHERE {visible} AND {created} GROUP BY t.status"),
            breakdowns.Statuses.Where(s => s.Count > 0).Select(s => $"{s.Status} {s.Count}").Order(StringComparer.Ordinal));
        Assert.Equal(
            await RowsAsync($"SELECT t.priority || ' ' || count(*) FROM nexus.tickets t WHERE {visible} AND {created} GROUP BY t.priority"),
            breakdowns.Priorities.Where(p => p.Count > 0).Select(p => $"{p.Priority} {p.Count}").Order(StringComparer.Ordinal));
        Assert.Equal(
            await RowsAsync(
                $"SELECT d.name || ' ' || count(*) FROM nexus.tickets t JOIN nexus.departments d ON d.id = t.department_id WHERE {visible} AND {created} GROUP BY d.name"),
            breakdowns.Departments.Select(d => $"{d.Department.Name} {d.Count}").Order(StringComparer.Ordinal));

        foreach (var (filter, count) in breakdowns.Statuses.Select(s => ($"status={s.Status}", s.Count))
            .Concat(breakdowns.Priorities.Select(p => ($"priority={p.Priority}", p.Count)))
            .Concat(breakdowns.Departments.Select(d => ($"departmentId={d.Department.Id}", d.Count))))
        {
            Assert.Equal((filter, count), (filter, await ListedAsync(browser, $"{createdFilter}&{filter}")));
        }

        var trends = await browser.GetAsync<DashboardTrends>($"/api/v1/dashboard/trends?{query}");
        Assert.Equal(summary.Created.Current, trends.Points.Sum(p => p.Created));
        Assert.Equal(summary.Resolved.Current, trends.Points.Sum(p => p.Resolved));

        // Reads the step of each ticket off PostgreSQL's own calendar.
        var step = trends.BucketSize switch { BucketSize.Hour => "hour", BucketSize.Week => "week", _ => "day" };
        Assert.Equal(range is "" or "custom" or "range=Last7Days" ? "day" : range == "range=Today" ? "hour" : "week", step);
        Assert.Equal(
            await RowsAsync(
                $"SELECT to_char(date_trunc('{step}', t.created_at, 'Europe/Belgrade') {Local}, 'YYYY-MM-DD HH24:MI') || ' ' || count(*) FROM nexus.tickets t WHERE {visible} AND {created} GROUP BY date_trunc('{step}', t.created_at, 'Europe/Belgrade')"),
            trends.Points.Where(p => p.Created > 0).Select(p => $"{StepOf(p, step)} {p.Created}").Order(StringComparer.Ordinal));
        Assert.Equal(
            await RowsAsync(
                $"SELECT to_char(date_trunc('{step}', t.resolved_at, 'Europe/Belgrade') {Local}, 'YYYY-MM-DD HH24:MI') || ' ' || count(*) || ' ' || round(extract(epoch FROM avg(t.resolved_at - t.created_at)) / 60) FROM nexus.tickets t WHERE {visible} AND {resolved} GROUP BY date_trunc('{step}', t.resolved_at, 'Europe/Belgrade')"),
            trends.Points.Where(p => p.Resolved > 0)
                .Select(p => $"{StepOf(p, step)} {p.Resolved} {p.AverageResolutionMinutes!.Value.ToString("F0", CultureInfo.InvariantCulture)}")
                .Order(StringComparer.Ordinal));
        Assert.All(trends.Points, p => Assert.Equal(p.Resolved == 0, p.AverageResolutionMinutes is null));
    }

    [Fact]
    public async Task The_workload_of_each_team_matches_the_database_and_the_ticket_list()
    {
        foreach (var person in Everyone)
        {
            using var browser = await SignInAsync(person);
            var workload = await browser.GetAsync<DashboardWorkload>("/api/v1/dashboard/workload");

            var expected = await RowsAsync(
                $"""
                SELECT concat_ws('|', d.name, coalesce(m.name, '-'), count(t.id),
                    count(t.id) FILTER (WHERE t.assignee_id IS NULL),
                    count(t.id) FILTER (WHERE t.due_at < now()),
                    count(t.id) FILTER (WHERE t.priority IN ('Critical', 'High')))
                FROM (SELECT id, department_id, name FROM nexus.teams UNION ALL SELECT NULL, id, NULL FROM nexus.departments) m
                JOIN nexus.departments d ON d.id = m.department_id
                LEFT JOIN nexus.tickets t
                    ON t.department_id = d.id AND t.team_id IS NOT DISTINCT FROM m.id AND t.deleted_at IS NULL AND {Unfinished}
                WHERE d.id IN ({DepartmentsOf(person)})
                GROUP BY d.id, d.name, m.id, m.name
                HAVING m.id IS NOT NULL OR count(t.id) > 0
                """);
            Assert.Equal(
                expected,
                workload.Teams
                    .Select(t => $"{t.Department.Name}|{t.Team?.Name ?? "-"}|{t.Open}|{t.Unassigned}|{t.Overdue}|{t.Urgent}")
                    .Order(StringComparer.Ordinal));
            Assert.Equal(person is "requester" or "owen.clarke", workload.Teams.Count == 0);

            foreach (var team in workload.Teams.Where(t => t.Team is not null))
            {
                var filter = $"teamId={team.Team!.Id}";
                Assert.Equal(team.Open, await ListedAsync(browser, $"{filter}&{UnfinishedFilter}"));
                Assert.Equal(team.Unassigned, await ListedAsync(browser, $"{filter}&{UnfinishedFilter}&assignee=none"));
                Assert.Equal(team.Overdue, await ListedAsync(browser, $"{filter}&overdue=true"));
                Assert.Equal(team.Urgent, await ListedAsync(browser, $"{filter}&{UnfinishedFilter}&priority=Critical&priority=High"));
            }
        }
    }

    [Fact]
    public async Task The_performance_of_each_agent_matches_the_database_and_the_ticket_list()
    {
        foreach (var person in new[] { "admin", "manager" })
        {
            using var browser = await SignInAsync(person);
            var report = await browser.GetAsync<DashboardPerformance>("/api/v1/dashboard/performance?range=Last90Days");

            // The history knows who the ticket belonged to when it was resolved, in another table and as text.
            var expected = await RowsAsync(
                $"""
                WITH resolved AS (
                    SELECT t.id, t.resolved_at - t.created_at AS duration, (
                        SELECT c ->> 'to' FROM nexus.ticket_history h, jsonb_array_elements(h.changes) c
                        WHERE h.ticket_id = t.id AND c ->> 'field' = 'assignee' AND h.occurred_at <= t.resolved_at
                        ORDER BY h.occurred_at DESC LIMIT 1) AS agent
                    FROM nexus.tickets t
                    WHERE t.deleted_at IS NULL AND t.department_id IN ({DepartmentsOf(person)})
                        AND (t.resolved_at {Local})::date >= {Today} - 89)
                SELECT concat_ws('|', u.display_name,
                    (SELECT count(*) FROM resolved r WHERE r.agent = u.display_name),
                    coalesce((SELECT round(extract(epoch FROM avg(r.duration)) / 60)::text FROM resolved r WHERE r.agent = u.display_name), '-'),
                    (SELECT count(*) FROM nexus.tickets t WHERE t.assignee_id = u.id AND t.deleted_at IS NULL
                        AND {Unfinished} AND t.department_id IN ({DepartmentsOf(person)})))
                FROM nexus.users u
                WHERE EXISTS (SELECT 1 FROM resolved r WHERE r.agent = u.display_name)
                    OR EXISTS (SELECT 1 FROM nexus.tickets t WHERE t.assignee_id = u.id AND t.deleted_at IS NULL
                        AND {Unfinished} AND t.department_id IN ({DepartmentsOf(person)}))
                """);
            Assert.NotEmpty(expected);
            Assert.Equal(
                expected,
                report.Agents
                    .Select(a => $"{a.Agent.DisplayName}|{a.Resolved}|{a.AverageResolutionMinutes?.ToString("F0", CultureInfo.InvariantCulture) ?? "-"}|{a.Open}")
                    .Order(StringComparer.Ordinal));
            Assert.Equal(expected.Count, report.AgentCount);
            Assert.Equal(report.Agents.OrderByDescending(a => a.Resolved).ThenByDescending(a => a.Open).Select(a => a.Agent), report.Agents.Select(a => a.Agent));

            var departments = string.Concat(report.DepartmentIds.Select(id => $"&departmentId={id}"));

            foreach (var agent in report.Agents)
            {
                Assert.Equal(agent.Open, await ListedAsync(browser, $"assignee={agent.Agent.Id}&{UnfinishedFilter}{departments}"));
            }
        }
    }

    [Fact]
    public async Task The_latest_activity_matches_the_database()
    {
        foreach (var person in Everyone)
        {
            using var browser = await SignInAsync(person);
            var items = await browser.GetAsync<List<DashboardActivityItem>>("/api/v1/dashboard/activity");

            Assert.Equal(
                await RowsAsync(
                    $"""
                    SELECT id::text FROM (
                        SELECT h.id FROM nexus.ticket_history h JOIN nexus.tickets t ON t.id = h.ticket_id
                        WHERE {VisibleTo(person)} AND (NOT h.is_internal OR t.department_id IN ({DepartmentsOf(person)}))
                        ORDER BY h.occurred_at DESC, h.id DESC LIMIT 12) latest
                    """),
                items.Select(i => i.Id.ToString()).Order(StringComparer.Ordinal));
            Assert.Equal(items.OrderByDescending(i => i.OccurredAt).Select(i => i.Id), items.Select(i => i.Id));
        }
    }

    [Fact]
    public async Task Tickets_due_soon_are_unfinished_and_due_within_a_week()
    {
        using var browser = await SignInAsync("admin");

        Assert.Equal(
            await CountAsync($"{VisibleTo("admin")} AND {Unfinished} AND t.due_at BETWEEN now() AND now() + interval '7 days'"),
            await ListedAsync(browser, "dueSoon=true"));
        Assert.Equal(0, await ListedAsync(browser, "dueSoon=true&overdue=true"));
    }

    private static string VisibleTo(string person) =>
        $"t.deleted_at IS NULL AND (t.requester_id = ({UserId(person)}) OR t.department_id IN ({DepartmentsOf(person)}))";

    /// <summary>The departments whose tickets this person handles.</summary>
    private static string DepartmentsOf(string person) => person switch
    {
        "admin" or "superadmin" => "SELECT id FROM nexus.departments",
        "requester" or "owen.clarke" => "SELECT NULL::uuid",
        _ => $"SELECT m.department_id FROM nexus.team_members tm JOIN nexus.teams m ON m.id = tm.team_id WHERE tm.user_id = ({UserId(person)})",
    };

    private static string UserId(string person) => $"SELECT id FROM nexus.users WHERE email = '{person}@nexus.example'";

    private static string StepOf(TrendPoint point, string step)
    {
        // The first week of a period is cut short, and PostgreSQL names it by its Monday.
        var monday = point.From.AddDays(-(((int)point.From.DayOfWeek + 6) % 7));
        var hour = TimeZoneInfo.ConvertTime(point.StartsAt, TimeZoneInfo.FindSystemTimeZoneById("Europe/Belgrade"));

        return step switch
        {
            "hour" => hour.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            "week" => $"{monday:yyyy-MM-dd} 00:00",
            _ => $"{point.From:yyyy-MM-dd} 00:00",
        };
    }

    private async Task<BrowserClient> SignInAsync(string person)
    {
        var browser = new BrowserClient(demo.Host);
        await browser.LoginAsync($"{person}@nexus.example");
        return browser;
    }

    private static async Task<int> ListedAsync(BrowserClient browser, string filter) =>
        (await browser.GetAsync<PagedResult<TicketListItem>>($"/api/v1/tickets?pageSize=1&{filter}")).TotalCount;

    private async Task<int> CountAsync(string condition) =>
        (int)await ScalarAsync<long>($"SELECT count(*) FROM nexus.tickets t WHERE {condition}");

    private async Task AssertMinutesAsync(string condition, double? actual)
    {
        var expected = await ScalarAsync<double?>(
            $"SELECT (extract(epoch FROM avg(t.resolved_at - t.created_at)) / 60)::float8 FROM nexus.tickets t WHERE {condition}");
        Assert.Equal(expected is null, actual is null);
        Assert.Equal(expected ?? 0, actual ?? 0, tolerance: 0.01);
    }

    private async Task<T?> ScalarAsync<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(demo.Host.DatabaseConnectionString);
        await connection.OpenAsync(Cancellation);
#pragma warning disable CA2100 // Written by this class; nothing in it comes from outside.
        await using var command = new NpgsqlCommand(sql, connection);
#pragma warning restore CA2100
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        Assert.True(await reader.ReadAsync(Cancellation));
        return await reader.IsDBNullAsync(0, Cancellation) ? default : await reader.GetFieldValueAsync<T>(0, Cancellation);
    }

    private async Task<List<string>> RowsAsync(string sql)
    {
        var rows = new List<string>();
        await using var connection = new NpgsqlConnection(demo.Host.DatabaseConnectionString);
        await connection.OpenAsync(Cancellation);
#pragma warning disable CA2100
        await using var command = new NpgsqlCommand(sql, connection);
#pragma warning restore CA2100
        await using var reader = await command.ExecuteReaderAsync(Cancellation);

        while (await reader.ReadAsync(Cancellation))
        {
            rows.Add(reader.GetString(0));
        }

        return [.. rows.Order(StringComparer.Ordinal)];
    }
}
