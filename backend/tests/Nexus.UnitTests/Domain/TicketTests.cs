using Nexus.Domain.Entities;
using Nexus.Domain.Enums;
using Nexus.Domain.Exceptions;

namespace Nexus.UnitTests.Domain;

public sealed class TicketTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Organization = Guid.NewGuid();

    [Fact]
    public void Every_status_has_a_way_forward_and_none_leads_to_itself()
    {
        foreach (var status in Enum.GetValues<TicketStatus>())
        {
            var next = TicketStatusTransitions.From(status);

            Assert.NotEmpty(next);
            Assert.DoesNotContain(status, next);
            // "New" describes a ticket nobody has looked at, so nothing leads back to it.
            Assert.DoesNotContain(TicketStatus.New, next);
        }
    }

    [Fact]
    public void A_refused_transition_changes_and_records_nothing()
    {
        var ticket = NewTicket();

        var exception = Assert.Throws<DomainException>(() => ticket.ChangeStatus(TicketStatus.PendingCustomer, Actor, Now));

        Assert.Equal("ticket.invalid_transition", exception.Code);
        Assert.Equal("A ticket that is new cannot be changed to pending customer.", exception.Message);
        Assert.Equal((TicketStatus.New, 1), (ticket.Status, ticket.Version));
        Assert.Single(ticket.History);
    }

    [Fact]
    public void An_edit_raises_the_version_once_and_gives_the_priority_its_own_entry()
    {
        var ticket = NewTicket();
        var vpn = Tag.Create(Organization, "VPN");

        var changed = ticket.Edit(
            new TicketEdit("Subject", "Longer text", TicketPriority.High, null, null, null, [vpn]), null, Actor, Now);

        Assert.True(changed);
        Assert.Equal(2, ticket.Version);
        Assert.Equal(
            [TicketAction.Created, TicketAction.PriorityChanged, TicketAction.Edited], ticket.History.Select(h => h.Action));
        Assert.Equal(
            [new TicketChange("description", "Text", "Longer text"), new TicketChange("tags", null, "vpn")],
            ticket.History.Last().Changes);
    }

    [Fact]
    public void A_new_priority_leaves_everything_else_alone()
    {
        var ticket = NewTicket();
        var vpn = Tag.Create(Organization, "vpn");
        var due = Now.AddDays(2);
        var category = Guid.NewGuid();
        ticket.Edit(new TicketEdit("Subject", "Text", TicketPriority.Medium, category, "Hardware", due, [vpn]), null, Actor, Now);

        Assert.False(ticket.ChangePriority(TicketPriority.Medium, Actor, Now));
        Assert.Equal(2, ticket.Version);

        Assert.True(ticket.ChangePriority(TicketPriority.Critical, Actor, Now));
        Assert.Equal(("Subject", "Text", category, due), (ticket.Subject, ticket.Description, ticket.CategoryId, ticket.DueAt));
        Assert.Equal([vpn], ticket.Tags);
        Assert.Equal((TicketPriority.Critical, 3), (ticket.Priority, ticket.Version));
        Assert.Equal(
            (TicketAction.PriorityChanged, 1), (ticket.History.Last().Action, ticket.History.Count(h => h.Action == TicketAction.PriorityChanged)));
    }

    [Fact]
    public void An_edit_without_a_difference_does_nothing()
    {
        var ticket = NewTicket();

        Assert.False(ticket.Edit(
            new TicketEdit(" Subject ", "Text", TicketPriority.Medium, null, null, null, []), null, Actor, Now));
        Assert.Equal(1, ticket.Version);
        Assert.Single(ticket.History);
    }

    [Fact]
    public void Tags_keep_the_ones_that_stay_and_have_a_limit()
    {
        var ticket = NewTicket();
        var (a, b, c) = (Tag.Create(Organization, "a"), Tag.Create(Organization, "b"), Tag.Create(Organization, "c"));
        SetTags(a, b);
        SetTags(b, c);

        Assert.Equal([b, c], ticket.Tags);
        var tooMany = Enumerable.Range(0, Ticket.MaxTags + 1).Select(i => Tag.Create(Organization, $"t{i}")).ToArray();
        Assert.Equal("ticket.too_many_tags", Assert.Throws<DomainException>(() => SetTags(tooMany)).Code);

        void SetTags(params Tag[] tags) =>
            ticket.Edit(new TicketEdit("Subject", "Text", TicketPriority.Medium, null, null, null, tags), null, Actor, Now);
    }

    [Fact]
    public void Moving_to_a_team_of_the_same_department_keeps_the_agents_period_open()
    {
        var (team, assignee) = (Guid.NewGuid(), Guid.NewGuid());
        var ticket = NewTicket();
        var names = new PlacementNames("IT", null, null, null);
        ticket.Place(new TicketPlacement(ticket.DepartmentId, null, assignee), names, names with { Assignee = "Ravi" }, Actor, Now);

        ticket.Place(
            new TicketPlacement(ticket.DepartmentId, team, assignee),
            names with { Assignee = "Ravi" }, names with { Team = "Desk", Assignee = "Ravi" }, Actor, Now.AddHours(1));

        Assert.Null(Assert.Single(ticket.Assignments).EndedAt);
        Assert.Equal([new TicketChange("team", null, "Desk")], ticket.History.Last().Changes);
    }

    [Fact]
    public void Related_pairs_are_the_same_from_either_side()
    {
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());

        var (first, second) = (RelatedTicket.Create(a, b), RelatedTicket.Create(b, a));

        Assert.Equal((first.TicketId, first.RelatedTicketId), (second.TicketId, second.RelatedTicketId));
        Assert.Throws<DomainException>(() => RelatedTicket.Create(a, a));
    }

    [Theory]
    [InlineData("NEX-000128", 128)]
    [InlineData(" nex-128 ", 128)]
    [InlineData("#128", 128)]
    [InlineData("128", 128)]
    [InlineData("NEX-1234567", 1_234_567)]
    [InlineData("0", null)]
    [InlineData("-5", null)]
    [InlineData("NEX-", null)]
    [InlineData("NEX-12a", null)]
    [InlineData("99999999999999999999", null)]
    [InlineData("", null)]
    public void Ticket_numbers_are_read_in_the_forms_people_type(string text, int? expected)
    {
        Assert.Equal(expected is not null, TicketNumber.TryParse(text, out var number));
        Assert.Equal(expected ?? number, number);
        Assert.Equal("NEX-000007", TicketNumber.Format(7));
    }

    private static Ticket NewTicket() => Ticket.Create(
        new NewTicket(
            Organization, Actor, Guid.NewGuid(), null, null, null, "Subject", "Text", TicketPriority.Medium, null, []),
        Actor,
        Now);
}
