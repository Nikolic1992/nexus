using Nexus.Application.Features.Administration;
using Nexus.Application.Identity;

namespace Nexus.UnitTests.Application;

public sealed class AccessTests
{
    private static Access Default(params string[] roles) => Access.Of(roles, roles.SelectMany(r => Roles.DefaultPermissions[r]));

    /// <summary>As shipped, everybody covers their own role and those below it.</summary>
    [Fact]
    public void The_roles_form_a_ladder()
    {
        for (var i = 0; i < RoleRules.Names.Count; i++)
        {
            for (var j = 0; j < RoleRules.Names.Count; j++)
            {
                Assert.Equal(i <= j, Default(RoleRules.Names[i]).Covers(Default(RoleRules.Names[j])));
            }
        }
    }

    [Fact]
    public void One_permission_more_is_enough_to_be_out_of_reach()
    {
        var admin = Access.Of([Roles.Admin], Roles.DefaultPermissions[Roles.Admin].Except([Permissions.TicketsDelete]));

        Assert.False(admin.Covers(Access.Of([Roles.Agent], [Permissions.TicketsDelete])));
        Assert.True(admin.Covers(Access.Of([Roles.Agent], [Permissions.TicketsRead])));
    }

    /// <summary>The same permissions reach further in some hands: an administrator sees every department.</summary>
    [Fact]
    public void Reach_and_the_highest_role_count_as_access()
    {
        string[] all = [.. Permissions.All];

        Assert.False(Access.Of([Roles.Manager], all).Covers(Access.Of([Roles.Admin], [])));
        Assert.False(Access.Of([Roles.Admin], all).Covers(Access.Of([Roles.SuperAdmin], [])));
        Assert.False(Access.Of([], all).Covers(Access.Of([Roles.Agent], [])));
        Assert.True(Access.Of([Roles.Agent, Roles.Admin], all).Covers(Access.Of([Roles.Admin], all)));
    }

    [Fact]
    public void What_is_shipped_is_allowed()
    {
        Assert.Equal(Roles.DefaultPermissions.Keys.Order(), RoleRules.Names.Order());
        Assert.All(RoleRules.Names, role => Assert.Empty(Roles.DefaultPermissions[role].Except(RoleRules.AllowedFor(role))));
        Assert.Empty(RoleRules.AllowedFor("Owner"));
    }
}
