using System.Globalization;
using System.Net;
using System.Text;
using Nexus.Application.Common;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.IntegrationTests.Dashboard;
using Nexus.IntegrationTests.Infrastructure;
using Npgsql;

namespace Nexus.IntegrationTests.Tickets;

public sealed class TicketExportTests(NexusApiFactory factory, DemoOrganization demo)
{
    private const string Path = "/api/v1/tickets/export";

    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Belgrade");

    private static readonly string[] Header =
    [
        "Number", "Subject", "Status", "Priority", "Department", "Team", "Requester", "Assignee",
        "Due (Europe/Belgrade)", "Created (Europe/Belgrade)", "Updated (Europe/Belgrade)",
        "SLA deadline (Europe/Belgrade)",
    ];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("superadmin")]
    [InlineData("admin")]
    [InlineData("manager")]
    [InlineData("agent")]
    [InlineData("requester")]
    [InlineData("ingrid.solberg")]
    [InlineData("owen.clarke")]
    public async Task An_export_holds_exactly_the_filtered_list_for_every_role(string person)
    {
        using var browser = new BrowserClient(demo.Host);
        await browser.LoginAsync($"{person}@nexus.example");
        var month = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zone).AddDays(-30).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var total = 0;

        foreach (var query in new[]
        {
            "",
            "sort=subject",
            "sort=-priority,dueAt",
            "sort=assignee,-number",
            "status=New&status=Open&status=PendingCustomer",
            "priority=Critical&priority=High&sort=createdAt",
            "assignee=me",
            "assignee=none&sort=-createdAt",
            "teamId=none",
            "requester=me",
            "watching=true",
            "overdue=true",
            "dueSoon=true",
            "sla=Breached&sort=slaDueAt",
            "sla=AtRisk&sla=OnTrack&sla=Paused&sort=-slaDueAt,number",
            "search=vpn",
            "tag=vpn",
            $"createdFrom={month}",
            $"resolvedFrom={month}&sort=department,subject",
        })
        {
            var listed = await ListAsync(browser, query);
            using var response = await browser.SendAsync(HttpMethod.Get, $"{Path}?{query}");
            var rows = await RowsAsync(response);

            Assert.Equal((query, Lines(listed)), (query, Lines(rows)));
            total += listed.Count;
        }

        Assert.True(total > 0);
    }

    [Fact]
    public async Task A_selection_is_exported_in_the_order_of_the_list_without_what_the_person_cannot_see()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var hr = await world.AddAsync(Roles.Agent, world.People);
        var admin = await world.AddAsync(Roles.Admin);
        var b = await agent.OpenAsync(world.It, "b");
        var a = await agent.OpenAsync(world.It, "a");
        await agent.OpenAsync(world.It, "not selected");
        var foreign = await hr.OpenAsync(world.Hr, "salary of a colleague");
        var deleted = await admin.OpenAsync(world.It, "deleted");
        using var gone = await admin.Browser.SendAsync(HttpMethod.Delete, $"/api/v1/tickets/{deleted.Id}?version=1");

        using var response = await agent.Browser.PostAsync(
            Path, new { ids = new[] { foreign.Id, b.Id, Guid.NewGuid(), deleted.Id, a.Id }, sort = "subject" });
        var rows = await RowsAsync(response);

        // No row, no gap and no remark about the other three.
        Assert.Equal(["a", "b"], rows.Select(r => r[1]));

        using var nothing = await agent.Browser.PostAsync(Path, new { ids = new[] { foreign.Id } });
        using var unknown = await agent.Browser.PostAsync(Path, new { ids = new[] { Guid.NewGuid() } });
        Assert.Equal(await nothing.Content.ReadAsStringAsync(Cancellation), await unknown.Content.ReadAsStringAsync(Cancellation));
        Assert.Empty(await RowsAsync(nothing));
    }

    [Fact]
    public async Task What_people_type_arrives_as_text()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        string[] subjects =
        [
            "=HYPERLINK(\"http://evil.example\",\"Click\")", "+381 11 123", "-1", "@SUM(A1:A9)", "＝1+1",
            "Štampač na 2. spratu", "打印机坏了", "Принтер, који \"не ради\"", "one; two", "'quoted'",
        ];

        foreach (var subject in subjects)
        {
            await admin.OpenAsync(world.It, subject);
        }

        using var response = await admin.Browser.SendAsync(HttpMethod.Get, $"{Path}?sort=number");
        var bytes = await response.Content.ReadAsByteArrayAsync(Cancellation);
        var text = Encoding.UTF8.GetString(bytes);

        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.Equal(
            [
                "'=HYPERLINK(\"http://evil.example\",\"Click\")", "'+381 11 123", "'-1", "'@SUM(A1:A9)", "'＝1+1",
                "Štampač na 2. spratu", "打印机坏了", "Принтер, који \"не ради\"", "one; two", "'quoted'",
            ],
            Parse(text[1..]).Skip(1).Select(r => r[1]));
        Assert.Contains(",\"Принтер, који \"\"не ради\"\"\",", text, StringComparison.Ordinal);
        Assert.EndsWith("\r\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Internal_notes_and_descriptions_stay_out_of_the_file()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await agent.OpenAsync(world.It);
        await agent.SayAsync(ticket.Id, "pineapple", isInternal: true);

        using var response = await agent.Browser.SendAsync(HttpMethod.Get, Path);
        var text = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Contains(ticket.Number, text, StringComparison.Ordinal);
        Assert.DoesNotContain("pineapple", text, StringComparison.Ordinal);
        Assert.DoesNotContain("this morning", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_answer_is_a_file_that_nobody_keeps()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);

        using var response = await admin.Browser.SendAsync(HttpMethod.Get, Path);

        var today = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zone).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal($"nexus-tickets-{today}.csv", response.Content.Headers.ContentDisposition?.FileName);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        // An empty list is still a table.
        Assert.Empty(await RowsAsync(response));
    }

    [Theory]
    [InlineData("?stauts=New")]
    [InlineData("?page=2")]
    [InlineData("?sort=password")]
    [InlineData("?assignee=someone")]
    [InlineData("?search=%00")]
    public async Task Unknown_filters_are_refused(string query)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);

        await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Get, Path + query);
    }

    [Fact]
    public async Task A_selection_has_limits()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var ids = Enumerable.Range(0, 501).Select(_ => Guid.NewGuid()).ToArray();

        foreach (var body in new object[]
        {
            new { ids }, new { ids = Array.Empty<Guid>() }, new { }, new { ids = ids[..1], sort = "password" }, new { ids = ids[..1], filter = "x" },
        })
        {
            await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Post, Path, body);
        }
    }

    /// <summary>
    /// PostgreSQL says that it is waiting for the reader while the first part is already here. That cannot
    /// happen if the result, or the file, is put together in memory before it is sent.
    /// </summary>
    [Fact]
    public async Task The_file_is_sent_while_the_database_is_still_reading()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await world.FillAsync(admin, 40_000, "row", new string('x', 140));

        using var response = await StartAsync(admin);
        await using var stream = await response.Content.ReadAsStreamAsync(Cancellation);
        await stream.ReadExactlyAsync(new byte[1000], Cancellation);
        await BlockedBackendAsync();

        // The rest arrives once somebody reads on.
        using var reader = new StreamReader(stream);
        var lines = 0;

        while (await reader.ReadLineAsync(Cancellation) is not null)
        {
            lines++;
        }

        Assert.True(lines > 39_900);
    }

    [Fact]
    public async Task A_file_that_breaks_off_does_not_look_complete()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        await world.FillAsync(admin, 40_000, "row", new string('x', 140));

        using var response = await StartAsync(admin);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var stream = await response.Content.ReadAsStreamAsync(Cancellation);
        await stream.ReadExactlyAsync(new byte[1000], Cancellation);
        var backend = await BlockedBackendAsync();
        Assert.Equal("True", await ScalarAsync($"SELECT pg_terminate_backend({backend})"));

        // Reading ends with an error, not with the end of the file.
        var error = await Assert.ThrowsAnyAsync<Exception>(() => stream.CopyToAsync(Stream.Null, Cancellation));
        Assert.IsNotType<OperationCanceledException>(error);
    }

    [Fact]
    public async Task One_person_runs_two_exports_at_a_time()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var other = await world.AddAsync(Roles.Admin);
        // More than fits into the buffers on the way, so that an export stays open until it is read.
        await world.FillAsync(admin, 2_000, "row", new string('x', 140));

        using (await StartAsync(admin))
        using (await StartAsync(admin))
        {
            using var third = await admin.Browser.SendAsync(HttpMethod.Get, Path);
            Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
            using var byOther = await other.Browser.SendAsync(HttpMethod.Get, $"{Path}?priority=High");
            Assert.Equal(HttpStatusCode.OK, byOther.StatusCode);
        }

        // Giving up frees the place again.
        for (var attempt = 0; ; attempt++)
        {
            using var again = await admin.Browser.SendAsync(HttpMethod.Get, $"{Path}?priority=High");

            if (again.IsSuccessStatusCode)
            {
                break;
            }

            Assert.True(attempt < 50, "The place was not freed.");
            await Task.Delay(100, Cancellation);
        }
    }

    [Fact]
    public async Task Signing_in_is_needed()
    {
        using var browser = new BrowserClient(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, await browser.StatusOfAsync(Path));
    }

    private static Task<HttpResponseMessage> StartAsync(Person person) =>
        person.Browser.SendAsync(HttpMethod.Get, $"{Path}?sort=number", completion: HttpCompletionOption.ResponseHeadersRead);

    /// <summary>Waits for a connection that has rows to give and nobody to take them.</summary>
    private async Task<string> BlockedBackendAsync()
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var id = await ScalarAsync(
                """
                SELECT max(pid)::text FROM pg_stat_activity
                WHERE datname = current_database() AND wait_event = 'ClientWrite' AND query LIKE '%nexus.tickets%'
                """);

            if (id is { Length: > 0 })
            {
                return id;
            }

            await Task.Delay(100, Cancellation);
        }

        Assert.Fail("No query is waiting for its reader.");
        return "";
    }

    private async Task<string?> ScalarAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(factory.DatabaseConnectionString);
        await connection.OpenAsync(Cancellation);
#pragma warning disable CA2100 // Written by this class; nothing in it comes from outside.
        await using var command = new NpgsqlCommand(sql, connection);
#pragma warning restore CA2100
        return (await command.ExecuteScalarAsync(Cancellation))?.ToString();
    }

    private static async Task<List<TicketListItem>> ListAsync(BrowserClient browser, string query)
    {
        var items = new List<TicketListItem>();

        for (var page = 1; ; page++)
        {
            var result = await browser.GetAsync<PagedResult<TicketListItem>>($"/api/v1/tickets?{query}&page={page}&pageSize=100");
            items.AddRange(result.Items);

            if (items.Count >= result.TotalCount)
            {
                return items;
            }
        }
    }

    private static string Lines(IEnumerable<TicketListItem> tickets) => Lines(tickets.Select(t => new[]
    {
        t.Number, t.Subject,
        t.Status.ToString().Replace("Customer", " customer", StringComparison.Ordinal).Replace("Internal", " internal", StringComparison.Ordinal)
            .Replace("InProgress", "In progress", StringComparison.Ordinal),
        t.Priority.ToString(), t.Department.Name, t.Team?.Name ?? "", t.Requester.DisplayName, t.Assignee?.DisplayName ?? "",
        Local(t.DueAt), Local(t.CreatedAt), Local(t.UpdatedAt), Local(t.Sla?.DueAt),
    }));

    private static string Lines(IEnumerable<string[]> rows) => string.Join('\n', rows.Select(r => string.Join('|', r)));

    private static string Local(DateTimeOffset? value) =>
        value is { } instant ? TimeZoneInfo.ConvertTime(instant, Zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "";

    /// <summary>The rows without the header, which is checked.</summary>
    private static async Task<List<string[]>> RowsAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync(Cancellation));
        Assert.Equal('\uFEFF', text[0]);
        var rows = Parse(text[1..]);
        Assert.Equal(Header, rows[0]);
        Assert.All(rows, r => Assert.Equal(Header.Length, r.Length));
        return rows[1..];
    }

    /// <summary>Reads RFC 4180, so that the tests do not take the word of the code that writes it.</summary>
    private static List<string[]> Parse(string text)
    {
        var rows = new List<string[]>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var isQuoted = false;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];

            if (isQuoted)
            {
                if (c != '"')
                {
                    cell.Append(c);
                }
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    cell.Append(text[++i]);
                }
                else
                {
                    isQuoted = false;
                }
            }
            else if (c == '"')
            {
                isQuoted = true;
            }
            else if (c is ',' or '\r')
            {
                row.Add(cell.ToString());
                cell.Clear();

                if (c == '\r')
                {
                    Assert.Equal('\n', text[++i]);
                    rows.Add([.. row]);
                    row.Clear();
                }
            }
            else
            {
                cell.Append(c);
            }
        }

        Assert.Empty(row);
        return rows;
    }
}
