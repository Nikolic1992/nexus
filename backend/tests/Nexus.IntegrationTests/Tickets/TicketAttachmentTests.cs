using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;
using Nexus.IntegrationTests.Infrastructure;

namespace Nexus.IntegrationTests.Tickets;

public sealed class TicketAttachmentTests(NexusApiFactory factory)
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_file_comes_back_unchanged_as_a_download()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await requester.OpenAsync(world.It);

        var file = await requester.AttachAsync(ticket.Id, "../../snímka 1.png", Png);
        using var response = await agent.Browser.SendAsync(HttpMethod.Get, $"/api/v1/attachments/{file.Id}");

        Assert.Equal(("snímka 1.png", "image/png", Png.Length), (file.FileName, file.ContentType, (int)file.SizeBytes));
        Assert.Equal(Png, await response.Content.ReadAsByteArrayAsync(Cancellation));
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("snímka 1.png", response.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal(file.Id, Assert.Single((await agent.ReadAsync(ticket.Id)).Attachments).Id);

        // The stored name is random and carries neither the original name nor an extension.
        var key = await factory.WithDbAsync(db =>
            db.TicketAttachments.Where(a => a.Id == file.Id).Select(a => a.StorageKey).SingleAsync(Cancellation));
        Assert.Matches("^[0-9a-f]{32}$", key);
        Assert.True(File.Exists(Path.Combine(factory.AttachmentFolder, key[..2], key)));
    }

    [Fact]
    public async Task Only_people_who_see_the_ticket_can_download_its_files()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        using var elsewhere = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var ticket = await requester.OpenAsync(world.It);
        var path = $"/api/v1/attachments/{(await requester.AttachAsync(ticket.Id, "a.txt", "x"u8.ToArray())).Id}";
        var admin = await world.AddAsync(Roles.Admin);

        foreach (var (person, expected) in new[]
        {
            (requester, HttpStatusCode.OK),
            (await world.AddAsync(Roles.Agent, world.Desk), HttpStatusCode.OK),
            (admin, HttpStatusCode.OK),
            (await world.AddAsync(Roles.Requester), HttpStatusCode.NotFound),
            (await world.AddAsync(Roles.Agent, world.People), HttpStatusCode.NotFound),
            (await elsewhere.AddAsync(Roles.SuperAdmin), HttpStatusCode.NotFound),
        })
        {
            Assert.Equal(expected, await person.Browser.StatusOfAsync(path));
        }

        using var anonymous = new BrowserClient(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, await anonymous.StatusOfAsync(path));

        using var deleted = await admin.Browser.SendAsync(HttpMethod.Delete, $"/api/v1/tickets/{ticket.Id}?version=1");
        Assert.Equal(HttpStatusCode.NotFound, await requester.Browser.StatusOfAsync(path));
    }

    public static TheoryData<string, byte[]> RefusedFiles => new()
    {
        { "setup.exe", "MZ"u8.ToArray() },
        { "invoice.pdf", "MZ this is a program"u8.ToArray() },
        { "photo.png", [0xFF, 0xD8, 0xFF, 0xE0] },
        { "page.html", "<script>alert(1)</script>"u8.ToArray() },
        { "drawing.svg", "<svg onload='alert(1)'/>"u8.ToArray() },
        { "notes.txt", [1, 0, 2] },
        { "report.docx", Archive("xl/workbook.xml") },
        { "macros.docx", Archive("word/document.xml", "word/vbaProject.bin") },
        { "archive.docx", "PK\u0003\u0004 but not an archive"u8.ToArray() },
        { "no-extension", "text"u8.ToArray() },
        { ".txt", "text"u8.ToArray() },
        { "empty.txt", [] },
        { "big.txt", new byte[AttachmentInspector.MaxBytes + 1] },
    };

    [Theory]
    [MemberData(nameof(RefusedFiles))]
    public async Task Files_that_are_not_allowed_are_refused(string name, byte[] content)
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var ticket = await requester.OpenAsync(world.It);

        var problem = await requester.Browser.RefusedAsync(
            HttpStatusCode.BadRequest, HttpMethod.Post, $"/api/v1/tickets/{ticket.Id}/attachments", Person.FileForm(name, content));

        Assert.True(problem.GetProperty("errors").TryGetProperty("file", out _));
        Assert.Empty((await requester.ReadAsync(ticket.Id)).Attachments);
    }

    [Fact]
    public async Task Allowed_formats_get_their_type_from_the_content()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var ticket = await requester.OpenAsync(world.It);

        foreach (var (name, content, type) in new[]
        {
            ("a.PDF", "%PDF-1.7"u8.ToArray(), "application/pdf"),
            ("a.csv", "a;b\nç;d"u8.ToArray(), "text/csv"),
            ("a.txt", (byte[])[0xFF, 0xFE, .. Encoding.Unicode.GetBytes("UTF-16")], "text/plain"),
            ("a.docx", Archive("word/document.xml"), "application/vnd.openxmlformats-officedocument.wordprocessingml.document"),
            ("full.log", Enumerable.Repeat((byte)'x', AttachmentInspector.MaxBytes).ToArray(), "text/plain"),
        })
        {
            Assert.Equal(type, (await requester.AttachAsync(ticket.Id, name, content)).ContentType);
        }
    }

    [Fact]
    public async Task A_request_far_above_the_limit_is_cut_off()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var ticket = await requester.OpenAsync(world.It);

        using var response = await requester.Browser.SendAsync(
            HttpMethod.Post,
            $"/api/v1/tickets/{ticket.Id}/attachments",
            Person.FileForm("big.txt", new byte[AttachmentInspector.MaxBytes * 2]));

        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.RequestEntityTooLarge });
    }

    [Fact]
    public async Task Files_join_only_messages_their_sender_wrote()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var agent = await world.AddAsync(Roles.Agent, world.Desk);
        var ticket = await requester.OpenAsync(world.It);
        var other = await requester.OpenAsync(world.It);
        var reply = await agent.SayAsync(ticket.Id, "Here is the form");
        var elsewhere = await requester.SayAsync(other.Id, "Mine, but on another ticket");

        // The message decides about visibility, whatever the request claims.
        var file = await agent.AttachAsync(ticket.Id, "form.txt", "x"u8.ToArray(), isInternal: true, reply.Id);
        Assert.False(file.IsInternal);
        Assert.Equal(reply.Id, Assert.Single((await requester.ReadAsync(ticket.Id)).Attachments).CommentId);

        foreach (var commentId in new[] { reply.Id, elsewhere.Id, Guid.NewGuid() })
        {
            var problem = await requester.Browser.RefusedAsync(
                HttpStatusCode.BadRequest,
                HttpMethod.Post,
                $"/api/v1/tickets/{ticket.Id}/attachments",
                Person.FileForm("a.txt", "x"u8.ToArray(), commentId: commentId));
            Assert.True(problem.GetProperty("errors").TryGetProperty("commentId", out _));
        }
    }

    [Fact]
    public async Task A_request_without_a_file_is_explained()
    {
        using var world = await TicketWorld.CreateAsync(factory);
        var requester = await world.AddAsync(Roles.Requester);
        var ticket = await requester.OpenAsync(world.It);
        using var form = new MultipartFormDataContent { { new StringContent("false"), "isInternal" } };
        form.Headers.ContentType ??= new MediaTypeHeaderValue("multipart/form-data");

        await requester.Browser.RefusedAsync(
            HttpStatusCode.BadRequest, HttpMethod.Post, $"/api/v1/tickets/{ticket.Id}/attachments", form);
    }

    private static byte[] Archive(params string[] entries)
    {
        using var stream = new MemoryStream();

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in entries.Prepend("[Content_Types].xml"))
            {
                using var entry = archive.CreateEntry(name).Open();
                entry.Write("<x/>"u8);
            }
        }

        return stream.ToArray();
    }
}
