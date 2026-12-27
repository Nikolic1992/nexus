using Nexus.Application.Features.Knowledge;

namespace Nexus.UnitTests.Application;

public sealed class SubjectWordsTests
{
    [Theory]
    [InlineData("My VPN isn’t working at home!", "vpn home")]
    [InlineData("Can't print: \"Error 0x80\" (HP-4200)", "print error 0x80 hp-4200")]
    [InlineData("printer Printer PRINTER", "printer")]
    [InlineData("Štampač ne radi", "štampač radi")]
    [InlineData("It does not work, please help", "")]
    [InlineData("!!! ... ' \\ | &", "")]
    [InlineData("   ", "")]
    public void Only_words_that_say_something_are_kept(string subject, string expected) =>
        Assert.Equal(expected, string.Join(' ', SubjectWords.Of(subject)));

    [Fact]
    public void A_long_subject_is_cut() =>
        Assert.Equal(12, SubjectWords.Of(string.Join(' ', Enumerable.Range(100, 40))).Count);
}
