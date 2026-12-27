using System.Net;
using System.Text.Json;
using Nexus.Application.Common;
using Nexus.Application.Features.Automation;
using Nexus.Application.Features.Sla;
using Nexus.Application.Identity;
using Nexus.IntegrationTests.Infrastructure;
using Nexus.IntegrationTests.Tickets;

namespace Nexus.IntegrationTests.Sla;

/// <summary>Who may manage policies, hours and rules, what is refused, and what two administrators do to each other.</summary>
public sealed class SlaManagementTests(NexusApiFactory factory)
{
    private const string Hours = "/api/v1/sla/business-hours";
    private const string Policies = "/api/v1/sla/policies";
    private const string Rules = "/api/v1/workflow-rules";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static readonly (HttpMethod Method, string Path)[] Endpoints =
    [
        (HttpMethod.Get, Policies),
        (HttpMethod.Post, Policies),
        (HttpMethod.Get, $"{Policies}/{Guid.Empty}"),
        (HttpMethod.Put, $"{Policies}/{Guid.Empty}"),
        (HttpMethod.Delete, $"{Policies}/{Guid.Empty}?version=1"),
        (HttpMethod.Get, Hours),
        (HttpMethod.Post, Hours),
        (HttpMethod.Get, $"{Hours}/{Guid.Empty}"),
        (HttpMethod.Put, $"{Hours}/{Guid.Empty}"),
        (HttpMethod.Delete, $"{Hours}/{Guid.Empty}?version=1"),
        (HttpMethod.Post, $"{Hours}/{Guid.Empty}/holidays"),
        (HttpMethod.Delete, $"{Hours}/{Guid.Empty}/holidays/{Guid.Empty}?version=1"),
        (HttpMethod.Get, Rules),
        (HttpMethod.Post, Rules),
        (HttpMethod.Get, $"{Rules}/{Guid.Empty}"),
        (HttpMethod.Put, $"{Rules}/{Guid.Empty}"),
        (HttpMethod.Delete, $"{Rules}/{Guid.Empty}?version=1"),
        (HttpMethod.Get, $"{Rules}/{Guid.Empty}/executions"),
    ];

    [Theory]
    [InlineData(Roles.Requester)]
    [InlineData(Roles.Agent)]
    [InlineData(Roles.Manager)]
    public async Task Without_the_permission_every_endpoint_refuses(string role)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var person = await world.AddAsync(role, role == Roles.Requester ? [] : [world.Desk]);

        foreach (var (method, path) in Endpoints)
        {
            using var response = await person.Browser.SendAsync(method, path, HasBody(method) ? new { } : null);
            Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{method} {path}: {response.StatusCode}");
        }
    }

    [Fact]
    public async Task Without_signing_in_every_endpoint_refuses()
    {
        using var browser = new BrowserClient(factory);

        foreach (var (method, path) in Endpoints)
        {
            using var response = await browser.SendAsync(method, path, HasBody(method) ? new { } : null);
            Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, $"{method} {path}: {response.StatusCode}");
        }
    }

    [Fact]
    public async Task Another_organisation_finds_and_changes_nothing()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        using var other = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var stranger = await other.AddAsync(Roles.Admin);
        var hours = await admin.AddHoursAsync();
        hours = await AddHolidayAsync(admin, hours, "2026-01-01");
        var policy = await admin.AddPolicyAsync(world.It, hours: hours.Id);
        var rule = await world.AddExampleRuleAsync(admin);
        var theirs = await stranger.AddHoursAsync();

        foreach (var path in new[] { Hours, Policies, Rules })
        {
            Assert.Equal(path == Hours ? 1 : 0, (await stranger.Browser.GetAsync<PagedResult<JsonElement>>(path)).TotalCount);
        }

        foreach (var (method, path, body) in new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Put, $"{Hours}/{hours.Id}", new { name = "Mine", periods = SlaWorld.Around(), version = hours.Version }),
            (HttpMethod.Delete, $"{Hours}/{hours.Id}?version={hours.Version}", null),
            (HttpMethod.Post, $"{Hours}/{hours.Id}/holidays", new { date = "2026-02-02", name = "Mine", version = hours.Version }),
            (HttpMethod.Delete, $"{Hours}/{hours.Id}/holidays/{hours.Holidays[0].Id}?version={hours.Version}", null),
            (HttpMethod.Put, $"{Policies}/{policy.Id}", PolicyBody("Mine", theirs.Id, version: policy.Version)),
            (HttpMethod.Delete, $"{Policies}/{policy.Id}?version={policy.Version}", null),
            (HttpMethod.Put, $"{Rules}/{rule.Id}", SlaWorld.RuleBody("Mine", new { priorities = new[] { "Low" }, setPriority = "High", version = rule.Version })),
            (HttpMethod.Delete, $"{Rules}/{rule.Id}?version={rule.Version}", null),
            (HttpMethod.Get, $"{Rules}/{rule.Id}/executions", null),
            (HttpMethod.Get, $"{Hours}/{hours.Id}", null),
            (HttpMethod.Get, $"{Policies}/{policy.Id}", null),
            (HttpMethod.Get, $"{Rules}/{rule.Id}", null),
        })
        {
            await stranger.Browser.RefusedAsync(HttpStatusCode.NotFound, method, path, body);
        }

        // Nor can they build on what belongs to somebody else.
        await RefusedAsync(stranger, Policies, PolicyBody("Mine", hours.Id), "businessHoursId");
        await RefusedAsync(stranger, Policies, PolicyBody("Mine", theirs.Id, world.It.Id), "departmentId");
        await RefusedAsync(stranger, Rules, SlaWorld.RuleBody("Mine", new { departmentId = world.It.Id, setPriority = "High" }), "departmentId");
        await RefusedAsync(stranger, Rules, SlaWorld.RuleBody("Mine", new { categoryId = world.Hardware.Id, setPriority = "High" }), "categoryId");

        Assert.Equal(hours.Version, (await admin.Browser.GetAsync<PagedResult<BusinessHoursItem>>(Hours)).Items.Single().Version);
        Assert.Equal(policy.Version, (await admin.Browser.GetAsync<PagedResult<SlaPolicyItem>>(Policies)).Items.Single().Version);
        Assert.Equal(rule.Version, (await admin.Browser.GetAsync<PagedResult<WorkflowRuleItem>>(Rules)).Items.Single().Version);
    }

    [Fact]
    public async Task A_change_based_on_an_old_version_is_refused_and_loses_nothing()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var hours = await admin.AddHoursAsync();
        var policy = await admin.AddPolicyAsync(world.It, hours: hours.Id);
        var rule = await world.AddExampleRuleAsync(admin);

        foreach (var (path, id, body) in new (string, Guid, Func<string, int, object>)[]
        {
            (Hours, hours.Id, (name, version) => new { name, periods = SlaWorld.Around(), version }),
            (Policies, policy.Id, (name, version) => PolicyBody(name, hours.Id, world.It.Id, version)),
            (Rules, rule.Id, (name, version) => SlaWorld.RuleBody(name, new { priorities = new[] { "Low" }, setPriority = "High", version })),
        })
        {
            // Two administrators save the same version at the same moment.
            var version = (await admin.Browser.GetAsync<PagedResult<JsonElement>>(path)).Items.Single().GetProperty("version").GetInt32();
            var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(async i =>
            {
                using var response = await admin.Browser.SendAsync(HttpMethod.Put, $"{path}/{id}", body($"Name {i}", version));
                return (Name: $"Name {i}", response.StatusCode);
            }));

            var winner = Assert.Single(answers, a => a.StatusCode == HttpStatusCode.OK).Name;
            Assert.Equal(5, answers.Count(a => a.StatusCode == HttpStatusCode.Conflict));
            var saved = (await admin.Browser.GetAsync<PagedResult<JsonElement>>(path)).Items.Single();
            Assert.Equal(saved.GetRawText(), (await admin.Browser.GetAsync<JsonElement>($"{path}/{id}")).GetRawText());
            Assert.Equal((winner, version + 1), (saved.GetProperty("name").GetString(), saved.GetProperty("version").GetInt32()));

            var problem = await admin.Browser.RefusedAsync(HttpStatusCode.Conflict, HttpMethod.Delete, $"{path}/{id}?version={version}");
            Assert.Equal("concurrency.conflict", problem.GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task A_name_a_department_and_a_day_are_taken_once_also_at_the_same_moment()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var hours = await admin.AddHoursAsync();

        await OnlyOneAsync(admin, Hours, _ => new { name = "Night shift", periods = SlaWorld.Around() }, "name");
        await OnlyOneAsync(admin, Policies, _ => PolicyBody("Same name", hours.Id, world.It.Id), "name");
        await OnlyOneAsync(admin, Policies, i => PolicyBody($"HR {i}", hours.Id, world.Hr.Id), "departmentId");
        await OnlyOneAsync(admin, Policies, i => PolicyBody($"General {i}", hours.Id), "departmentId");
        await OnlyOneAsync(admin, Rules, _ => SlaWorld.RuleBody("Same", new { priorities = new[] { "Low" }, setPriority = "High" }), "name");

        hours = await AddHolidayAsync(admin, hours, "2026-12-25");
        await RefusedAsync(admin, $"{Hours}/{hours.Id}/holidays", new { date = "2026-12-25", name = "Again", version = hours.Version }, "date");
    }

    [Fact]
    public async Task What_makes_no_sense_is_refused_with_the_field()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var hours = await admin.AddHoursAsync();
        object[] target = [new { priority = "High", firstResponseMinutes = 60 }];

        object Policy(object[]? targets = null, int warningPercent = 80, Guid? departmentId = null, params object[] escalations) =>
            new { name = "P", departmentId, businessHoursId = hours.Id, warningPercent, targets = targets ?? target, escalations };

        foreach (var (path, body, field) in new (string, object, string)[]
        {
            (Hours, new { name = " ", periods = SlaWorld.Around() }, "name"),
            (Hours, new { name = "Never", periods = Array.Empty<object>() }, "periods"),
            ($"{Hours}/{hours.Id}/holidays", new { name = "X", version = hours.Version }, "date"),
            (Policies, Policy(targets: []), "targets"),
            (Policies, Policy(targets: [new { priority = "High" }]), "targets"),
            (Policies, Policy(targets: [new { priority = "High", resolutionMinutes = 0 }]), "targets"),
            (Policies, Policy(targets: [.. target, .. target]), "targets"),
            (Policies, Policy(warningPercent: 100), "warningPercent"),
            (Policies, Policy(escalations: new { kind = "Resolution", trigger = "Breached" }), "escalations"),
            (Policies, Policy(escalations: new { kind = "Resolution", trigger = "Breached", teamId = world.Desk.Id }), "escalations"),
            (Policies, Policy(departmentId: world.It.Id, escalations: new { kind = "Resolution", trigger = "Breached", teamId = world.People.Id }), "escalations"),
            (Policies, Policy(departmentId: Guid.NewGuid()), "departmentId"),
            (Rules, SlaWorld.RuleBody("R", new { setPriority = "High" }), "priorities"),
            (Rules, SlaWorld.RuleBody("R", new { priorities = new[] { "Low" } }), "teamId"),
            (Rules, SlaWorld.RuleBody("R", new { priorities = new[] { "Low" }, teamId = world.Desk.Id }), "departmentId"),
            (Rules, SlaWorld.RuleBody("R", new { departmentId = world.It.Id, setPriority = "High", assigneeId = admin.Id }), "assigneeId"),
            (Rules, SlaWorld.RuleBody("R", new { departmentId = world.It.Id, teamId = world.People.Id }), "teamId"),
            (Rules, SlaWorld.RuleBody("R", new { departmentId = world.It.Id, categoryId = world.Leave.Id, setPriority = "High" }), "categoryId"),
            (Rules, SlaWorld.RuleBody("R", new { priorities = new[] { "Low" }, setPriority = "High" }, position: 0), "position"),
        })
        {
            await RefusedAsync(admin, path, body, field);
        }

        // Not understood at all: without this, the first would mean all of Sunday, and the second whichever day has that number.
        foreach (var period in new object[] { new { }, new { day = 1, opensAt = "09:00:00", closesAt = "17:00:00" } })
        {
            await admin.Browser.RefusedAsync(
                HttpStatusCode.BadRequest, HttpMethod.Post, Hours, new { name = "Unclear", periods = new[] { period } });
        }

        foreach (var path in new[] { Hours, Policies, Rules })
        {
            await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Get, $"{path}?sort=organizationId");
            await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Get, $"{path}?pageSize=1000");
            await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Get, $"{path}?department=x");
        }
    }

    [Fact]
    public async Task Hours_in_use_stay_and_everything_else_can_be_deleted()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var hours = await admin.AddHoursAsync();
        var policy = await admin.AddPolicyAsync(world.It, hours: hours.Id);
        hours = (await admin.Browser.GetAsync<PagedResult<BusinessHoursItem>>(Hours)).Items.Single();
        Assert.Equal((1, "Europe/Belgrade"), (hours.PolicyCount, hours.TimeZone));

        var problem = await admin.Browser.RefusedAsync(
            HttpStatusCode.UnprocessableEntity, HttpMethod.Delete, $"{Hours}/{hours.Id}?version={hours.Version}");
        Assert.Equal("business_hours.in_use", problem.GetProperty("code").GetString());

        hours = await AddHolidayAsync(admin, hours, "2026-05-01");
        hours = await admin.Browser.SendAsync<BusinessHoursItem>(
            HttpMethod.Delete, $"{Hours}/{hours.Id}/holidays/{hours.Holidays.Single().Id}?version={hours.Version}");
        Assert.Empty(hours.Holidays);

        await DeleteAsync(admin, $"{Policies}/{policy.Id}?version={policy.Version}");
        await DeleteAsync(admin, $"{Hours}/{hours.Id}?version={hours.Version}");
        var rule = await world.AddExampleRuleAsync(admin);
        await admin.OpenCriticalAsync(world.It);
        await DeleteAsync(admin, $"{Rules}/{rule.Id}?version={rule.Version}");

        foreach (var path in new[] { Hours, Policies, Rules })
        {
            Assert.Equal(0, (await admin.Browser.GetAsync<PagedResult<JsonElement>>(path)).TotalCount);
        }
    }

    [Fact]
    public async Task Lists_are_sorted_and_paged_by_the_server()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var admin = await world.AddAsync(Roles.Admin);
        var beta = await admin.AddHoursAsync("Beta");
        await admin.AddHoursAsync("Alpha");
        await admin.Browser.SendAsync<SlaPolicyItem>(HttpMethod.Post, Policies, PolicyBody("General", beta.Id));
        await admin.Browser.SendAsync<SlaPolicyItem>(HttpMethod.Post, Policies, PolicyBody("Zeta", beta.Id, world.It.Id));
        await admin.Browser.SendAsync<SlaPolicyItem>(HttpMethod.Post, Policies, PolicyBody("Eta", beta.Id, world.Hr.Id));

        Assert.Equal(["Alpha", "Beta"], await NamesAsync(admin, Hours));
        Assert.Equal(["Beta"], await NamesAsync(admin, $"{Hours}?sort=-name&pageSize=1"));
        Assert.Equal(["Eta", "General", "Zeta"], await NamesAsync(admin, Policies));
        // Human Resources, IT Support, and the one for everybody else last in either direction.
        Assert.Equal(["Eta", "Zeta", "General"], await NamesAsync(admin, $"{Policies}?sort=department"));
        Assert.Equal(["Zeta", "Eta", "General"], await NamesAsync(admin, $"{Policies}?sort=-department"));
        Assert.Equal(["General"], await NamesAsync(admin, $"{Policies}?sort=department&pageSize=2&page=2"));
    }

    private static bool HasBody(HttpMethod method) => method == HttpMethod.Post || method == HttpMethod.Put;


    private static object PolicyBody(string name, Guid hours, Guid? department = null, int version = 0) => new
    {
        name,
        departmentId = department,
        businessHoursId = hours,
        warningPercent = 80,
        targets = new[] { new { priority = "High", firstResponseMinutes = 60, resolutionMinutes = 480 } },
        escalations = Array.Empty<object>(),
        version,
    };

    private static Task<BusinessHoursItem> AddHolidayAsync(Person admin, BusinessHoursItem hours, string date) =>
        admin.Browser.SendAsync<BusinessHoursItem>(
            HttpMethod.Post, $"{Hours}/{hours.Id}/holidays", new { date, name = "Holiday", version = hours.Version });

    private static async Task RefusedAsync(Person admin, string path, object body, string field)
    {
        var problem = await admin.Browser.RefusedAsync(HttpStatusCode.BadRequest, HttpMethod.Post, path, body);
        Assert.True(
            problem.GetProperty("errors").TryGetProperty(field, out _),
            $"{path} {JsonSerializer.Serialize(body)}: {problem.GetProperty("errors")}");
    }

    private static async Task OnlyOneAsync(Person admin, string path, Func<int, object> body, string field)
    {
        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(async i =>
        {
            using var response = await admin.Browser.SendAsync(HttpMethod.Post, path, body(i));
            return (response.StatusCode, Text: await response.Content.ReadAsStringAsync(Cancellation));
        }));

        Assert.Single(answers, a => a.StatusCode == HttpStatusCode.Created);
        Assert.All(answers.Where(a => a.StatusCode != HttpStatusCode.Created), a =>
        {
            Assert.Equal(HttpStatusCode.BadRequest, a.StatusCode);
            Assert.Contains($"\"{field}\"", a.Text, StringComparison.Ordinal);
        });
    }

    private static async Task DeleteAsync(Person admin, string path)
    {
        using var response = await admin.Browser.SendAsync(HttpMethod.Delete, path);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task<IEnumerable<string?>> NamesAsync(Person admin, string path) =>
        (await admin.Browser.GetAsync<PagedResult<JsonElement>>(path)).Items.Select(i => i.GetProperty("name").GetString());
}
