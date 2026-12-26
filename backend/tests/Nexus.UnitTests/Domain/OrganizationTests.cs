using Nexus.Domain.Entities;
using Nexus.Domain.Exceptions;

namespace Nexus.UnitTests.Domain;

public sealed class OrganizationTests
{
    [Fact]
    public void Create_normalises_text()
    {
        var organization = Organization.Create("  Contoso  ", " Contoso-EU ", "Europe/Belgrade");

        Assert.Equal("Contoso", organization.Name);
        Assert.Equal("contoso-eu", organization.Slug);
    }

    [Theory]
    [InlineData("Mars/Olympus_Mons")]
    [InlineData("Central European Standard Time")] // A Windows id: works on some machines only.
    [InlineData("")]
    public void Create_rejects_anything_but_an_iana_time_zone(string timeZoneId)
    {
        var exception = Assert.Throws<DomainException>(() => Organization.Create("Contoso", "contoso", timeZoneId));

        Assert.Equal("organization.invalid_time_zone", exception.Code);
    }
}
