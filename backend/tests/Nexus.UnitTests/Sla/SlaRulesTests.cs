using System.Globalization;
using Nexus.Domain.Entities;
using Nexus.Domain.Enums;
using Nexus.Domain.Sla;

namespace Nexus.UnitTests.Sla;

/// <summary>
/// Office hours are 09:00 to 17:00 in Belgrade, Monday to Friday. 4 January 2027 is a Monday. The general
/// policy gives a medium ticket one hour to the first response and eight to the resolution.
/// </summary>
public sealed class SlaRulesTests
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Belgrade");
    private static readonly Guid It = Guid.NewGuid();
    private static readonly Guid Hr = Guid.NewGuid();

    private readonly BusinessHours office = Hours(new(9, 0), new(17, 0));
    private readonly BusinessHours always = Hours(TimeOnly.MinValue, TimeOnly.MinValue, weekend: true);
    private readonly SlaPolicy general;
    private readonly SlaPolicy it;
    private readonly Story story;

    public SlaRulesTests()
    {
        general = Policy(null, office, (TicketPriority.Critical, 30, 120), (TicketPriority.Medium, 60, 480));
        it = Policy(It, always, (TicketPriority.Medium, 30, 240), (TicketPriority.Low, null, 600));
        story = new Story(Rules(general, it));
    }

    [Fact]
    public void A_new_ticket_gets_a_deadline_for_each_target()
    {
        story.Do("2027-01-04T16:30");

        Assert.Equal(Local("2027-01-05T09:30"), story.FirstResponse.DueAt);
        Assert.Equal(Local("2027-01-05T16:30"), story.Resolution.DueAt);
        // 80 per cent of eight hours are 6:24.
        Assert.Equal(Local("2027-01-05T14:54"), story.Resolution.WarnAt);
    }

    [Fact]
    public void The_departments_policy_comes_before_the_general_one()
    {
        story.Department = It;
        story.Do("2027-01-09T12:00");
        Assert.Equal(Local("2027-01-09T16:00"), story.Resolution.DueAt);

        // Without a target for a priority there is nothing to measure, whatever the general policy says.
        var low = new Story(Rules(general, it)) { Department = It, Priority = TicketPriority.Low };
        low.Do("2027-01-09T12:00");
        Assert.Equal([SlaKind.Resolution], low.Tracking.Select(t => t.Kind));

        var critical = new Story(Rules(general, it)) { Department = It, Priority = TicketPriority.Critical };
        critical.Do("2027-01-09T12:00");
        Assert.Empty(critical.Tracking);
    }

    [Fact]
    public void Waiting_for_the_requester_stops_the_resolution_clock_only()
    {
        story.Do("2027-01-04T09:00");
        story.Do("2027-01-04T12:00", TicketStatus.PendingCustomer);

        Assert.Equal((null, null), (story.Resolution.DueAt, story.Resolution.WarnAt));
        Assert.Equal(Local("2027-01-04T12:00"), story.Resolution.PausedAt);
        Assert.Equal(TimeSpan.FromHours(3), story.Resolution.Consumed);

        // The question went unanswered for two days: five hours are left whenever the clock goes on.
        story.Do("2027-01-06T13:00", TicketStatus.InProgress);
        Assert.Equal(Local("2027-01-07T10:00"), story.Resolution.DueAt);
        Assert.Null(story.Resolution.PausedAt);

        // The first response was due on Monday all along.
        Assert.Equal(Local("2027-01-04T10:00"), story.FirstResponse.BreachedAt);
    }

    [Fact]
    public void Pausing_and_resuming_at_night_or_at_the_weekend_costs_nothing()
    {
        story.Do("2027-01-08T15:00");
        story.Do("2027-01-08T20:00", TicketStatus.PendingCustomer);
        story.Do("2027-01-10T11:00", TicketStatus.Open);

        Assert.Equal(TimeSpan.FromHours(2), story.Resolution.Consumed);
        Assert.Equal(Local("2027-01-11T15:00"), story.Resolution.DueAt);
    }

    [Theory]
    [InlineData("2027-03-26T15:00", "2027-03-29T09:00", "2027-03-29T15:00")]
    [InlineData("2027-10-29T15:00", "2027-11-01T09:00", "2027-11-01T15:00")]
    public void A_pause_over_a_clock_change_leaves_the_rest_as_it_was(string opened, string resumed, string expected)
    {
        story.Do(opened);
        story.Do(Local(opened).AddHours(20), TicketStatus.PendingCustomer);
        story.Do(resumed, TicketStatus.Open);

        Assert.Equal(Local(expected), story.Resolution.DueAt);
    }

    [Fact]
    public void Doing_nothing_changes_nothing()
    {
        story.Do("2027-01-04T09:00");
        var due = story.Resolution.DueAt;
        var since = story.Resolution.RunningSince;

        story.Do("2027-01-04T09:47", TicketStatus.InProgress);

        Assert.Equal((due, since, TimeSpan.Zero), (story.Resolution.DueAt, story.Resolution.RunningSince, story.Resolution.Consumed));
    }

    [Fact]
    public void An_answer_completes_the_first_response_and_a_resolution_completes_both()
    {
        story.Do("2027-01-04T09:00");
        story.IsAnswered = true;
        story.Do("2027-01-04T09:20");
        Assert.Equal((Local("2027-01-04T09:20"), null), (story.FirstResponse.CompletedAt, story.FirstResponse.BreachedAt));
        Assert.Null(story.Resolution.CompletedAt);

        var other = new Story(Rules(general));
        other.Do("2027-01-04T09:00");
        other.Do("2027-01-04T09:30", TicketStatus.Resolved);
        Assert.All(other.Tracking, t => Assert.Equal(Local("2027-01-04T09:30"), t.CompletedAt));
        Assert.All(other.Tracking, t => Assert.Equal(TimeSpan.FromMinutes(30), t.Consumed));
    }

    [Fact]
    public void Reopening_goes_on_where_the_resolution_stopped()
    {
        story.Do("2027-01-04T09:00");
        story.Do("2027-01-04T15:00", TicketStatus.Resolved);
        story.Do("2027-01-20T10:00", TicketStatus.Closed);
        story.Do("2027-01-21T10:00", TicketStatus.Reopened);

        Assert.Null(story.Resolution.CompletedAt);
        Assert.Equal(Local("2027-01-21T12:00"), story.Resolution.DueAt);
        // It was resolved without a reply, long after the hour.
        Assert.Equal(Local("2027-01-04T15:00"), story.FirstResponse.CompletedAt);
        Assert.Equal(Local("2027-01-04T10:00"), story.FirstResponse.BreachedAt);
    }

    [Fact]
    public void Finishing_late_is_a_breach_at_the_deadline_even_if_nobody_was_watching()
    {
        story.Do("2027-01-04T09:00");
        var changes = story.Do("2027-01-07T09:00", TicketStatus.Resolved);

        Assert.Equal([SlaKind.FirstResponse, SlaKind.Resolution], changes.Missed.Select(t => t.Kind));
        Assert.Equal(Local("2027-01-04T17:00"), story.Resolution.BreachedAt);
        Assert.Equal(Local("2027-01-07T09:00"), story.Resolution.CompletedAt);

        // Reported once, and reopening does not undo it.
        Assert.Empty(story.Do("2027-01-08T09:00", TicketStatus.Reopened).Missed);
        Assert.Equal((Local("2027-01-04T17:00"), null), (story.Resolution.BreachedAt, story.Resolution.CompletedAt));
        Assert.Equal(Local("2027-01-04T17:00"), story.Resolution.DueAt);
    }

    [Fact]
    public void A_new_priority_changes_the_target_and_keeps_what_was_used()
    {
        story.Do("2027-01-04T09:00");
        story.Priority = TicketPriority.Critical;
        story.Do("2027-01-04T10:00");

        // Two hours, one of them gone. The first response was missed at 10:00 sharp, under the old target.
        Assert.Equal(Local("2027-01-04T11:00"), story.Resolution.DueAt);
        Assert.Equal(Local("2027-01-04T10:00"), story.FirstResponse.BreachedAt);

        story.Priority = TicketPriority.Medium;
        story.Do("2027-01-04T10:30");
        Assert.Equal(Local("2027-01-04T17:00"), story.Resolution.DueAt);
    }

    [Fact]
    public void A_target_that_is_already_used_up_is_due_now_and_not_in_the_past()
    {
        story.Do("2027-01-04T09:00");
        story.Priority = TicketPriority.Critical;
        story.Do("2027-01-04T14:00");

        Assert.Equal(Local("2027-01-04T14:00"), story.Resolution.DueAt);
    }

    [Fact]
    public void Moving_to_another_department_counts_the_rest_in_its_hours()
    {
        story.Do("2027-01-08T15:00");
        story.Department = It;
        story.Do("2027-01-08T16:00");

        // Four hours in IT, one of them gone, around the clock from here.
        Assert.Equal(Local("2027-01-08T19:00"), story.Resolution.DueAt);
    }

    [Fact]
    public void Changing_a_policy_reaches_open_tickets_and_keeps_what_was_used()
    {
        story.Do("2027-01-04T09:00");
        general.Change(Terms(null, office, (TicketPriority.Medium, 60, 600)));
        story.Rules = Rules(general);
        story.Do("2027-01-04T11:00");

        // Ten hours, two of them gone.
        Assert.Equal(Local("2027-01-05T11:00"), story.Resolution.DueAt);
    }

    [Fact]
    public void Changing_the_hours_counts_the_past_in_the_old_ones()
    {
        story.Do("2027-01-04T09:00");
        var before = Calendars();
        office.Change("Short days", Week(new(9, 0), new(12, 0), weekend: false));
        office.AddHoliday(new DateOnly(2027, 1, 6), "Christmas Eve");
        story.Rules = Rules(general);
        story.Do("2027-01-04T15:00", previous: before);

        // Six of eight hours are gone. Two remain, and there are three on Tuesday.
        Assert.Equal(TimeSpan.FromHours(6), story.Resolution.Consumed);
        Assert.Equal(Local("2027-01-05T11:00"), story.Resolution.DueAt);
    }

    [Fact]
    public void Without_a_policy_only_what_was_missed_stays_on_record()
    {
        story.Do("2027-01-04T09:00");
        story.Rules = Rules();
        story.Do("2027-01-04T10:30");

        Assert.Equal([SlaKind.FirstResponse], story.Tracking.Select(t => t.Kind));
        Assert.Equal(Local("2027-01-04T10:00"), story.FirstResponse.BreachedAt);

        // A policy that comes later gives the full time from then on.
        story.Rules = Rules(general);
        story.Do("2027-01-05T09:00");
        Assert.Equal(Local("2027-01-05T17:00"), story.Resolution.DueAt);

        story.Do("2027-01-05T10:00", TicketStatus.Resolved);
        story.Rules = Rules();
        story.Do("2027-01-05T11:00", TicketStatus.Reopened);
        Assert.Equal([SlaKind.FirstResponse], story.Tracking.Select(t => t.Kind));
    }

    [Fact]
    public void An_old_ticket_starts_with_the_policy_and_an_answered_one_needs_no_first_response()
    {
        story.IsAnswered = true;
        story.Do("2027-01-04T09:00", TicketStatus.PendingCustomer);

        Assert.Equal([SlaKind.Resolution], story.Tracking.Select(t => t.Kind));
        Assert.Equal((Local("2027-01-04T09:00"), null), (story.Resolution.PausedAt, story.Resolution.DueAt));

        var finished = new Story(Rules(general));
        finished.Do("2027-01-04T09:00", TicketStatus.Closed);
        Assert.Empty(finished.Tracking);
    }

    [Fact]
    public void A_calendar_without_time_gives_no_deadline_and_can_be_repaired()
    {
        var before = Calendars();
        var closed = new Dictionary<Guid, WorkingCalendar> { [office.Id] = new(Zone, [], []) };
        story.Rules = new SlaRules([general], closed);
        story.Do("2027-01-04T09:00");
        Assert.Equal((null, null), (story.Resolution.DueAt, story.Resolution.WarnAt));
        Assert.False(story.Resolution.BreachIfDue(Local("2099-01-01T00:00")));

        story.Rules = new SlaRules([general], before);
        story.Do("2027-01-05T09:00", previous: closed);
        Assert.Equal(Local("2027-01-05T17:00"), story.Resolution.DueAt);
    }

    [Fact]
    public void A_deadline_is_announced_once_and_missed_once()
    {
        story.Do("2027-01-04T09:00");
        var tracking = story.Resolution;

        Assert.False(tracking.WarnIfClose(Local("2027-01-04T15:23")));
        Assert.True(tracking.WarnIfClose(Local("2027-01-04T15:24")));
        Assert.False(tracking.WarnIfClose(Local("2027-01-04T15:25")));
        Assert.False(tracking.BreachIfDue(Local("2027-01-04T16:59")));
        Assert.True(tracking.BreachIfDue(Local("2027-01-04T17:00")));
        Assert.False(tracking.BreachIfDue(Local("2027-01-04T17:01")));

        // The other target was missed without a warning. A late one would say nothing.
        Assert.True(story.FirstResponse.BreachIfDue(Local("2027-01-04T17:00")));
        Assert.False(story.FirstResponse.WarnIfClose(Local("2027-01-04T17:00")));
    }

    private static DateTimeOffset Local(string value)
    {
        var time = DateTime.Parse(value, CultureInfo.InvariantCulture);
        return new DateTimeOffset(time, Zone.GetUtcOffset(time));
    }

    private static List<WorkingPeriod> Week(TimeOnly opensAt, TimeOnly closesAt, bool weekend) =>
        [.. Enum.GetValues<DayOfWeek>()
            .Where(day => weekend || day is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            .Select(day => new WorkingPeriod(day, opensAt, closesAt))];

    private static BusinessHours Hours(TimeOnly opensAt, TimeOnly closesAt, bool weekend = false) =>
        BusinessHours.Create(Guid.NewGuid(), "Hours", Week(opensAt, closesAt, weekend));

    private static SlaPolicyTerms Terms(
        Guid? department, BusinessHours hours, params (TicketPriority Priority, int? FirstResponse, int? Resolution)[] targets) =>
        new("Policy", department, hours.Id, 80, [.. targets.Select(t => new SlaTargetTerms(t.Priority, t.FirstResponse, t.Resolution))], []);

    private static SlaPolicy Policy(
        Guid? department, BusinessHours hours, params (TicketPriority Priority, int? FirstResponse, int? Resolution)[] targets) =>
        SlaPolicy.Create(Guid.NewGuid(), Terms(department, hours, targets));

    private Dictionary<Guid, WorkingCalendar> Calendars() =>
        new() { [office.Id] = office.ToCalendar(Zone), [always.Id] = always.ToCalendar(Zone) };

    private SlaRules Rules(params SlaPolicy[] policies) => new(policies, Calendars());

    /// <summary>One ticket through time.</summary>
    private sealed class Story(SlaRules rules)
    {
        private readonly Guid id = Guid.NewGuid();

        public List<SlaTracking> Tracking { get; } = [];

        public SlaRules Rules { get; set; } = rules;

        public Guid Department { get; set; } = Hr;

        public TicketPriority Priority { get; set; } = TicketPriority.Medium;

        public bool IsAnswered { get; set; }

        public SlaTracking FirstResponse => Tracking.Single(t => t.Kind == SlaKind.FirstResponse);

        public SlaTracking Resolution => Tracking.Single(t => t.Kind == SlaKind.Resolution);

        public SlaChanges Do(
            string at, TicketStatus status = TicketStatus.Open, Dictionary<Guid, WorkingCalendar>? previous = null) =>
            Do(Local(at), status, previous);

        public SlaChanges Do(DateTimeOffset at, TicketStatus status, Dictionary<Guid, WorkingCalendar>? previous = null)
        {
            var changes = Rules.Follow(new SlaSubject(id, Department, Priority, status, IsAnswered), Tracking, at, previous);
            Tracking.RemoveAll(t => changes.Removed.Contains(t));
            Tracking.AddRange(changes.Added);
            return changes;
        }
    }
}
