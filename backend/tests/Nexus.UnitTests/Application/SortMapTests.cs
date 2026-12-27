using Nexus.Application.Common;

namespace Nexus.UnitTests.Application;

public sealed class SortMapTests
{
    private static readonly SortMap<(string Name, int? Size)> Fields = new SortMap<(string Name, int? Size)>()
        .Add("name", r => r.Name)
        .Add("size", r => r.Size, isMissing: r => r.Size == null);

    private static readonly IQueryable<(string Name, int? Size)> Rows =
        new (string, int?)[] { ("b", 1), ("a", 2), ("c", null), ("d", 1) }.AsQueryable();

    [Theory]
    [InlineData(null, "abcd")]
    [InlineData("-name", "dcba")]
    [InlineData("size,name", "bdac")]
    [InlineData("-size,-name", "adbc")]
    public void Terms_apply_in_order_and_missing_values_come_last(string? sort, string expected) =>
        Assert.Equal(expected, string.Concat(Fields.Apply(Rows, sort, "name").Select(r => r.Name)));

    [Theory]
    [InlineData(null, "cabd")]
    [InlineData("-name", "cdba")]
    [InlineData("size,name", "cbda")]
    public void Rows_that_come_first_do_so_in_every_order(string? sort, string expected) =>
        Assert.Equal(expected, string.Concat(Fields.Apply(Rows, sort, "name", first: r => r.Name == "c").Select(r => r.Name)));

    [Theory]
    [InlineData("password")]
    [InlineData("Name")]
    [InlineData("name desc")]
    [InlineData("name,name")]
    [InlineData("name,-name")]
    [InlineData("name,")]
    [InlineData("-")]
    public void Anything_else_is_not_a_sort_expression(string sort)
    {
        Assert.False(Fields.IsValid(sort));
        Assert.Throws<ArgumentException>(() => Fields.Apply(Rows, sort, "name"));
    }
}
