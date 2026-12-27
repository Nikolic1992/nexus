using Nexus.Application.Features.Tickets;

namespace Nexus.UnitTests.Application;

/// <summary>The scope is part of every cache key, so two people with one scope see each other's numbers.</summary>
public sealed class TicketViewerTests
{
    private static readonly Guid It = Guid.NewGuid();
    private static readonly Guid Hr = Guid.NewGuid();

    private readonly TicketViewer agent = new(Guid.NewGuid(), Guid.NewGuid(), TimeZoneInfo.Utc, false, [It, Hr], []);

    [Fact]
    public void The_scope_changes_with_everything_that_visibility_depends_on()
    {
        Assert.NotEqual(agent.Scope, (agent with { UserId = Guid.NewGuid() }).Scope);
        Assert.NotEqual(agent.Scope, (agent with { DepartmentIds = [It] }).Scope);
        Assert.NotEqual(agent.Scope, (agent with { DepartmentIds = [] }).Scope);
        Assert.NotEqual(agent.Scope, (agent with { SeesWholeOrganization = true }).Scope);
    }

    [Fact]
    public void The_scope_ignores_what_visibility_does_not_depend_on()
    {
        Assert.Equal(agent.Scope, (agent with { DepartmentIds = [Hr, It], Permissions = ["reports.read"] }).Scope);

        var admin = agent with { SeesWholeOrganization = true };
        Assert.Equal(admin.Scope, (admin with { UserId = Guid.NewGuid(), DepartmentIds = [] }).Scope);
    }
}
