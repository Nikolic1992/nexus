using Nexus.Domain.Entities;
using Nexus.Domain.Exceptions;

namespace Nexus.UnitTests.Domain;

public sealed class DepartmentTests
{
    private static readonly Guid OrganizationId = Guid.CreateVersion7();

    [Fact]
    public void Create_normalises_key_and_starts_active()
    {
        var department = Department.Create(OrganizationId, " it ", "IT Support", "   ");

        Assert.Equal("IT", department.Key);
        Assert.Null(department.Description);
        Assert.True(department.IsActive);
    }

    [Theory]
    [InlineData("", "IT Support", "department.invalid_key")]
    [InlineData("THIRTEENCHARS", "IT Support", "department.invalid_key")]
    [InlineData("IT", "   ", "department.invalid_name")]
    public void Create_rejects_blank_or_oversized_text(string key, string name, string expectedCode)
    {
        var exception = Assert.Throws<DomainException>(() => Department.Create(OrganizationId, key, name));

        Assert.Equal(expectedCode, exception.Code);
    }
}
