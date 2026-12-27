using Nexus.Application.Common;

namespace Nexus.UnitTests.Application;

public sealed class CsvTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("Printer", "Printer")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    [InlineData("two\nlines", "\"two\nlines\"")]
    [InlineData("two\r\nlines", "\"two\r\nlines\"")]
    [InlineData("a;b", "\"a;b\"")]
    [InlineData("a\tb", "\"a\tb\"")]
    [InlineData(" padded", "\" padded\"")]
    [InlineData("padded ", "\"padded \"")]
    [InlineData("Štampač ne radi", "Štampač ne radi")]
    [InlineData("打印机坏了 🖨️", "打印机坏了 🖨️")]
    [InlineData("הדפסה", "הדפסה")]
    [InlineData("it's fine", "it's fine")]
    [InlineData("3 - 2 = 1", "3 - 2 = 1")]
    public void Text_arrives_as_it_is_and_is_quoted_when_it_has_to_be(string? value, string expected) =>
        Assert.Equal($"{expected}\r\n", Csv.Line(value));

    [Theory]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("+1", "'+1")]
    [InlineData("-1", "'-1")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("=HYPERLINK(\"http://x\",\"y\")", "\"'=HYPERLINK(\"\"http://x\"\",\"\"y\"\")\"")]
    [InlineData("\t=1", "\"'\t=1\"")]
    [InlineData("\r=1", "\"'\r=1\"")]
    [InlineData("\n=1", "\"'\n=1\"")]
    [InlineData("\t1", "\"'\t1\"")]
    [InlineData("  =1", "'  =1")]
    [InlineData("\u00A0=1", "'\u00A0=1")]
    [InlineData("＝1", "'＝1")]
    [InlineData("＋1", "'＋1")]
    [InlineData("－1", "'－1")]
    [InlineData("＠x", "'＠x")]
    public void Nothing_can_start_a_formula(string value, string expected) =>
        Assert.Equal($"{expected}\r\n", Csv.Line(value));

    [Fact]
    public void Cells_are_separated_by_commas_and_empty_ones_keep_their_place() =>
        Assert.Equal("a,,\"b,c\",\r\n", Csv.Line("a", null, "b,c", ""));
}
