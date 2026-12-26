using System.Net;
using Nexus.Application.Common;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.Domain.Enums;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Tickets;

public sealed class InternalNoteTests(NexusApiFactory factory)
{
    private const string Secret = "zebra-quarterdeck";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(Roles.Requester)]
    [InlineData(Roles.Agent)]
    [InlineData(Roles.Manager)]
    public async Task Internal_content_reaches_the_person_who_asked_by_no_route(string requesterRole)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        // Staff of another department are requesters here like anyone else.
        var requester = requesterRole == Roles.Requester
            ? await world.AddAsync(Roles.Requester)
            : await world.AddAsync(requesterRole, world.People);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await requester.OpenAsync(world.It);
        var other = await agent.OpenAsync(world.It, $"Linked {Secret}");
        var before = await requester.ReadAsync(ticket.Id);

        var note = await agent.SayAsync(ticket.Id, Secret, isInternal: true);
        var file = await agent.AttachAsync(ticket.Id, $"{Secret}.txt", "x"u8.ToArray(), isInternal: true);
        var noteFile = await agent.AttachAsync(ticket.Id, $"{Secret}-2.txt", "x"u8.ToArray(), commentId: note.Id);
        await agent.Browser.SendAsync<TicketDetail>(
            HttpMethod.Post, $"/api/v1/tickets/{ticket.Id}/related", new { number = other.Number });

        foreach (var path in new[]
        {
            $"/api/v1/tickets/{ticket.Id}", $"/api/v1/tickets/{ticket.Id}/comments", $"/api/v1/tickets/{ticket.Id}/history",
            "/api/v1/tickets", $"/api/v1/tickets?search={Secret}", "/api/v1/tags",
        })
        {
            using var response = await requester.Browser.SendAsync(HttpMethod.Get, path);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.DoesNotContain(Secret, await response.Content.ReadAsStringAsync(Cancellation), StringComparison.Ordinal);
        }

        // Counts and times would reveal that something is hidden.
        var comments = await requester.Browser.GetAsync<PagedResult<TicketCommentItem>>($"/api/v1/tickets/{ticket.Id}/comments");
        var history = await requester.Browser.GetAsync<PagedResult<TicketHistoryItem>>($"/api/v1/tickets/{ticket.Id}/history");
        var after = await requester.ReadAsync(ticket.Id);
        Assert.Equal(0, comments.TotalCount);
        Assert.Equal(1, history.TotalCount);
        Assert.Equal(before.UpdatedAt, after.UpdatedAt);
        Assert.Equal(before.Version, after.Version);
        Assert.Empty(after.Attachments);
        Assert.Empty(after.RelatedTickets);

        Assert.Equal(HttpStatusCode.NotFound, await requester.Browser.StatusOfAsync($"/api/v1/attachments/{file.Id}"));
        Assert.Equal(HttpStatusCode.NotFound, await requester.Browser.StatusOfAsync($"/api/v1/attachments/{noteFile.Id}"));

        // The note's identifier is not confirmed either.
        await requester.Browser.RefusedAsync(
            HttpStatusCode.BadRequest,
            HttpMethod.Post,
            $"/api/v1/tickets/{ticket.Id}/attachments",
            Person.FileForm("a.txt", "x"u8.ToArray(), commentId: note.Id));
    }

    [Fact]
    public async Task The_department_sees_notes_and_can_tell_them_from_replies()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var colleague = await world.AddAsync(Roles.Manager, world.Network);
        var ticket = await requester.OpenAsync(world.It);
        await agent.SayAsync(ticket.Id, "We are on it.");
        await agent.SayAsync(ticket.Id, "Not looking good.", isInternal: true);

        var comments = await colleague.Browser.GetAsync<PagedResult<TicketCommentItem>>($"/api/v1/tickets/{ticket.Id}/comments");
        var history = await colleague.Browser.GetAsync<PagedResult<TicketHistoryItem>>($"/api/v1/tickets/{ticket.Id}/history");

        Assert.Equal([("Not looking good.", true), ("We are on it.", false)], comments.Items.Select(c => (c.Body, c.IsInternal)));
        Assert.Equal(
            [(TicketAction.CommentAdded, true), (TicketAction.CommentAdded, false), (TicketAction.Created, false)],
            history.Items.Select(h => (h.Action, h.IsInternal)));
    }

    [Theory]
    [InlineData(Roles.Requester)]
    [InlineData(Roles.Agent)]
    public async Task A_note_from_a_requester_is_refused_and_not_published(string role)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = role == Roles.Agent ? await world.AddAsync(role, world.People) : await world.AddAsync(role);
        var ticket = await requester.OpenAsync(world.It);

        var problem = await requester.Browser.RefusedAsync(
            HttpStatusCode.Forbidden, HttpMethod.Post, $"/api/v1/tickets/{ticket.Id}/comments", new { body = Secret, isInternal = true });
        await requester.Browser.RefusedAsync(
            HttpStatusCode.Forbidden,
            HttpMethod.Post,
            $"/api/v1/tickets/{ticket.Id}/attachments",
            Person.FileForm("a.txt", "x"u8.ToArray(), isInternal: true));

        Assert.Equal("auth.forbidden", problem.GetProperty("code").GetString());
        Assert.False(ticket.Abilities.WriteNotes);
        var comments = await requester.Browser.GetAsync<PagedResult<TicketCommentItem>>($"/api/v1/tickets/{ticket.Id}/comments");
        Assert.Equal(0, comments.TotalCount);
    }

    [Fact]
    public async Task A_transferred_ticket_takes_its_notes_to_the_new_department()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var hrAgent = await world.AddAsync(Roles.Agent, world.People);
        var itAgent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await hrAgent.OpenAsync(world.It);
        await itAgent.SayAsync(ticket.Id, Secret, isInternal: true);
        var path = $"/api/v1/tickets/{ticket.Id}/comments";
        Assert.Equal(0, (await hrAgent.Browser.GetAsync<PagedResult<TicketCommentItem>>(path)).TotalCount);

        using var moved = await itAgent.Browser.PostAsync(
            $"/api/v1/tickets/{ticket.Id}/assign", new { ticket.Version, departmentId = world.Hr.Id });

        Assert.Equal(HttpStatusCode.NoContent, moved.StatusCode);
        Assert.Equal(1, (await hrAgent.Browser.GetAsync<PagedResult<TicketCommentItem>>(path)).TotalCount);
        Assert.Equal(HttpStatusCode.NotFound, await itAgent.Browser.StatusOfAsync(path));
    }
}
