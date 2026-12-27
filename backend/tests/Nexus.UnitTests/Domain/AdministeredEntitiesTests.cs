using Nexus.Domain.Entities;
using Nexus.Domain.Exceptions;

namespace Nexus.UnitTests.Domain;

/// <summary>What administrators change. Each change counts the version up, so that a stale one is noticed.</summary>
public sealed class AdministeredEntitiesTests
{
    [Fact]
    public void Every_change_makes_a_new_version()
    {
        var organization = Organization.Create("Test", "test", "Europe/Belgrade");
        var department = Department.Create(organization.Id, "IT", "IT");
        var team = Team.Create(department.Id, "Desk");
        var category = TicketCategory.Create(department.Id, "Hardware");

        organization.ChangeTimeZone("UTC");
        department.Change(" IT Support ", "  ", isActive: false);
        team.Change("Service Desk", isActive: true);
        category.Change("Devices", isActive: false);

        Assert.Equal([2, 2, 2, 2], new[] { organization.Version, department.Version, team.Version, category.Version });
        Assert.Equal(("UTC", "IT Support", null, false), (organization.TimeZoneId, department.Name, department.Description, department.IsActive));
        Assert.Equal(("Service Desk", true, "Devices", false), (team.Name, team.IsActive, category.Name, category.IsActive));
    }

    [Fact]
    public void A_refused_change_leaves_everything_as_it_was()
    {
        var organization = Organization.Create("Test", "test", "Europe/Belgrade");
        var department = Department.Create(organization.Id, "IT", "IT");

        Assert.Throws<DomainException>(() => organization.ChangeTimeZone("Europe/Atlantis"));
        Assert.Throws<DomainException>(() => department.Change(" ", null, isActive: false));

        Assert.Equal(("Europe/Belgrade", 1), (organization.TimeZoneId, organization.Version));
        Assert.Equal(("IT", true, 1), (department.Name, department.IsActive, department.Version));
    }
}
