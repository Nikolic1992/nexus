using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Domain.Entities;
using Nexus.Infrastructure.Persistence;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Tickets;

/// <summary>
/// An organisation of its own with two departments. Tests run in parallel on one database, and this keeps
/// them from seeing each other's tickets.
/// </summary>
internal sealed class TicketWorld : IDisposable
{
    private readonly List<Person> people = [];

    private TicketWorld(WebApplicationFactory<Program> host, Organization organization) =>
        (Host, Organization) = (host, organization);

    public WebApplicationFactory<Program> Host { get; }

    public Organization Organization { get; }

    public required Department It { get; init; }

    public required Department Hr { get; init; }

    public required Team Desk { get; init; }

    public required Team Network { get; init; }

    public required Team People { get; init; }

    public required TicketCategory Hardware { get; init; }

    public required TicketCategory Leave { get; init; }

    public static async Task<TicketWorld> CreateAsync(WebApplicationFactory<Program> host)
    {
        var organization = Organization.Create("Test", $"test-{Guid.NewGuid():N}", "Europe/Belgrade");
        var it = Department.Create(organization.Id, "IT", "IT Support");
        var hr = Department.Create(organization.Id, "HR", "Human Resources");
        var world = new TicketWorld(host, organization)
        {
            It = it,
            Hr = hr,
            Desk = Team.Create(it.Id, "Service Desk"),
            Network = Team.Create(it.Id, "Network"),
            People = Team.Create(hr.Id, "People Operations"),
            Hardware = TicketCategory.Create(it.Id, "Hardware"),
            Leave = TicketCategory.Create(hr.Id, "Leave"),
        };

        await host.WithDbAsync(db =>
        {
            db.AddRange(organization, it, hr, world.Desk, world.Network, world.People, world.Hardware, world.Leave);
            return db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });
        return world;
    }

    /// <summary>Creates an account and signs it in.</summary>
    public async Task<Person> AddAsync(string role, params Team[] teams)
    {
        var user = ApplicationUser.Create(Organization.Id, BrowserClient.NewEmail(), $"{role} {people.Count + 1}");

        await using (var scope = Host.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await users.CreateAsync(user, BrowserClient.Password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);

            var db = scope.ServiceProvider.GetRequiredService<NexusDbContext>();
            db.TeamMembers.AddRange(teams.Select(t => TeamMember.Create(t.Id, user.Id)));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var person = new Person(user.Id, user.DisplayName, user.Email!, new BrowserClient(Host));
        await person.Browser.LoginAsync(person.Email);
        people.Add(person);
        return person;
    }

    /// <summary>
    /// Adds many tickets of IT without going through the API, and without history. Their subjects are the
    /// word, a number and the padding.
    /// </summary>
    public Task<int> FillAsync(Person requester, int count, string word, string padding = "") => Host.WithDbAsync(db =>
        db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO nexus.tickets (id, organization_id, number, subject, description, status, priority,
                requester_id, department_id, version, created_at, updated_at)
            SELECT gen_random_uuid(), {Organization.Id}, nextval('nexus.ticket_numbers'), {word} || ' ' || i || {padding}, 'x', 'New', 'Medium',
                {requester.Id}, {It.Id}, 1, now(), now()
            FROM generate_series(1, {count}) i
            """,
            TestContext.Current.CancellationToken));

    public void Dispose() => people.ForEach(p => p.Browser.Dispose());
}

internal sealed record Person(Guid Id, string Name, string Email, BrowserClient Browser)
{
    public Task<TicketDetail> OpenAsync(Department department, string subject = "Printer is on fire", object? more = null) =>
        Browser.SendAsync<TicketDetail>(HttpMethod.Post, "/api/v1/tickets", more ?? new
        {
            subject,
            description = "It happened this morning.",
            departmentId = department.Id,
        });

    public Task<TicketDetail> ReadAsync(Guid ticketId) => Browser.GetAsync<TicketDetail>($"/api/v1/tickets/{ticketId}");

    public Task<TicketCommentItem> SayAsync(Guid ticketId, string body, bool isInternal = false) =>
        Browser.SendAsync<TicketCommentItem>(HttpMethod.Post, $"/api/v1/tickets/{ticketId}/comments", new { body, isInternal });

    public Task<TicketAttachmentItem> AttachAsync(
        Guid ticketId, string name, byte[] content, bool isInternal = false, Guid? commentId = null) =>
        Browser.SendAsync<TicketAttachmentItem>(
            HttpMethod.Post, $"/api/v1/tickets/{ticketId}/attachments", FileForm(name, content, isInternal, commentId));

    public static MultipartFormDataContent FileForm(
        string name, byte[] content, bool isInternal = false, Guid? commentId = null)
    {
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        // Written as browsers write it: the name unencoded, in UTF-8.
        file.Headers.TryAddWithoutValidation("Content-Disposition", $"form-data; name=\"file\"; filename=\"{name}\"");
        var form = new MultipartFormDataContent { HeaderEncodingSelector = (_, _) => Encoding.UTF8 };
        form.Add(file);
        form.Add(new StringContent(isInternal ? "true" : "false"), "isInternal");

        if (commentId is { } id)
        {
            form.Add(new StringContent(id.ToString()), "commentId");
        }

        return form;
    }
}
