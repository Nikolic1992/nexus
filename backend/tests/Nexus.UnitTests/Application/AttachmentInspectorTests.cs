using Nexus.Application.Features.Tickets;
using Nexus.Domain.Entities;

namespace Nexus.UnitTests.Application;

public sealed class AttachmentInspectorTests
{
    [Theory]
    [InlineData("report.pdf", "report.pdf")]
    [InlineData("C:\\Users\\me\\report.pdf", "report.pdf")]
    [InlineData("../../etc/passwd.txt", "passwd.txt")]
    [InlineData("a\r\nSet-Cookie: x.txt", "aSet-Cookie x.txt")]
    [InlineData("a\"b.txt", "ab.txt")]
    // A right-to-left override makes "exe.txt" look like "txt.exe", or the other way round.
    [InlineData("photo\u202Egnp.txt", "photognp.txt")]
    [InlineData("half \ud83d emoji.txt", "half  emoji.txt")]
    [InlineData("štampač 🖨.txt", "štampač 🖨.txt")]
    [InlineData("noextension", null)]
    [InlineData(".txt", null)]
    [InlineData("name.", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void File_names_are_reduced_to_something_safe_to_show(string? name, string? expected) =>
        Assert.Equal(expected, AttachmentInspector.CleanFileName(name));

    [Fact]
    public void Long_names_keep_their_extension_and_whole_characters()
    {
        var name = AttachmentInspector.CleanFileName(string.Concat(Enumerable.Repeat("🖨", 200)) + ".docx");

        Assert.NotNull(name);
        Assert.InRange(name.Length, TicketAttachment.FileNameMaxLength - 1, TicketAttachment.FileNameMaxLength);
        Assert.EndsWith("🖨.docx", name, StringComparison.Ordinal);
    }
}
