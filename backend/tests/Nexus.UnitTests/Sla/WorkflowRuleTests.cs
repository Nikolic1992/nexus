using Nexus.Domain.Entities;
using Nexus.Domain.Enums;
using Nexus.Domain.Exceptions;

namespace Nexus.UnitTests.Sla;

public sealed class WorkflowRuleTests
{
    private static readonly Guid It = Guid.NewGuid();
    private static readonly Guid Hr = Guid.NewGuid();
    private static readonly Guid Hardware = Guid.NewGuid();

    private static readonly WorkflowRuleTerms CriticalInIt = new(
        "Critical IT tickets", true, 1, It, null, [TicketPriority.Critical], Guid.NewGuid(), null, null);

    [Fact]
    public void All_conditions_have_to_hold()
    {
        var rule = WorkflowRule.Create(Guid.NewGuid(), CriticalInIt with { CategoryId = Hardware });

        Assert.True(rule.Matches(new RuleFacts(It, Hardware, TicketPriority.Critical)));
        Assert.False(rule.Matches(new RuleFacts(It, null, TicketPriority.Critical)));
        Assert.False(rule.Matches(new RuleFacts(Hr, Hardware, TicketPriority.Critical)));
        Assert.False(rule.Matches(new RuleFacts(It, Hardware, TicketPriority.High)));
    }

    [Fact]
    public void A_rule_runs_when_its_conditions_begin_to_hold_and_not_again_while_they_do()
    {
        var rule = WorkflowRule.Create(Guid.NewGuid(), CriticalInIt);
        var critical = new RuleFacts(It, null, TicketPriority.Critical);

        Assert.True(rule.BeginsToMatch(null, critical));
        Assert.True(rule.BeginsToMatch(critical with { Priority = TicketPriority.Low }, critical));
        Assert.True(rule.BeginsToMatch(critical with { DepartmentId = Hr }, critical));
        Assert.False(rule.BeginsToMatch(critical, critical with { CategoryId = Hardware }));
        Assert.False(rule.BeginsToMatch(critical, critical with { Priority = TicketPriority.High }));
    }

    [Fact]
    public void A_rule_without_condition_action_or_the_department_of_its_team_is_refused()
    {
        foreach (var (terms, code) in new[]
        {
            (CriticalInIt with { DepartmentId = null, Priorities = [] }, "workflow.no_condition"),
            (CriticalInIt with { TeamId = null }, "workflow.no_action"),
            (CriticalInIt with { DepartmentId = null }, "workflow.incomplete_action"),
            (CriticalInIt with { TeamId = null, AssigneeId = Guid.NewGuid(), SetPriority = TicketPriority.High }, "workflow.incomplete_action"),
        })
        {
            Assert.Equal(code, Assert.Throws<DomainException>(() => WorkflowRule.Create(Guid.NewGuid(), terms)).Code);
        }
    }
}
