using Nexus.Application.Features.Audit;
using Nexus.Domain.Entities;

namespace Nexus.UnitTests.Application;

public sealed class AuditFieldsTests
{
    [Fact]
    public void Only_what_differs_is_noted()
    {
        var before = new AuditFields().Add("name", "Old").Add("position", "1").Add("team", null);
        var after = new AuditFields().Add("name", "New").Add("position", "1").Add("team", "Network");

        Assert.Equal([new AuditChange("name", "Old", "New"), new("team", null, "Network")], AuditFields.Compare(before, after));
        Assert.Empty(AuditFields.Compare(before, before));
    }

    [Fact]
    public void A_new_or_deleted_record_is_noted_with_every_field_that_has_a_value()
    {
        var fields = new AuditFields().Add("name", "Standard").Add("department", "");

        Assert.Equal([new AuditChange("name", null, "Standard")], AuditFields.Compare(null, fields));
        Assert.Equal([new AuditChange("name", "Standard", null)], AuditFields.Compare(fields, null));
    }

    [Fact]
    public void Of_several_values_with_one_name_those_that_come_and_go_are_noted()
    {
        var before = new AuditFields().Add("holiday", "1 May").Add("holiday", "25 December");
        var after = new AuditFields().Add("holiday", "25 December").Add("holiday", "1 January").Add("holiday", "2 January");

        Assert.Equal(
            [new AuditChange("holiday", "1 May", "1 January"), new("holiday", null, "2 January")], AuditFields.Compare(before, after));
    }
}
