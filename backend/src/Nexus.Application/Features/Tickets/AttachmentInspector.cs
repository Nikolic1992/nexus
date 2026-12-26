using System.IO.Compression;
using System.Text;
using Nexus.Domain.Entities;

namespace Nexus.Application.Features.Tickets;

/// <summary>
/// Decides whether an uploaded file may be stored, and as what. The extension picks the expected format and
/// the content has to match it, so an executable renamed to "invoice.pdf" is refused. What the browser
/// claimed about the type is ignored.
/// </summary>
public static class AttachmentInspector
{
    public const int MaxBytes = 10 * 1024 * 1024;

    private const string OfficeDocument = "application/vnd.openxmlformats-officedocument.";

    private static readonly byte[] Zip = [0x50, 0x4B, 0x03, 0x04];

    private static readonly Dictionary<string, (string ContentType, Func<Stream, bool> Matches)> Formats =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [".png"] = ("image/png", s => StartsWith(s, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])),
            [".jpg"] = ("image/jpeg", s => StartsWith(s, [0xFF, 0xD8, 0xFF])),
            [".jpeg"] = ("image/jpeg", s => StartsWith(s, [0xFF, 0xD8, 0xFF])),
            [".gif"] = ("image/gif", s => StartsWith(s, "GIF87a"u8) || StartsWith(s, "GIF89a"u8)),
            [".webp"] = ("image/webp", s => StartsWith(s, "RIFF"u8) && StartsWith(s, "WEBP"u8, offset: 8)),
            [".pdf"] = ("application/pdf", s => StartsWith(s, "%PDF-"u8)),
            [".txt"] = ("text/plain", IsText),
            [".log"] = ("text/plain", IsText),
            [".csv"] = ("text/csv", IsText),
            [".docx"] = ($"{OfficeDocument}wordprocessingml.document", s => IsOfficeDocument(s, "word/")),
            [".xlsx"] = ($"{OfficeDocument}spreadsheetml.sheet", s => IsOfficeDocument(s, "xl/")),
            [".pptx"] = ($"{OfficeDocument}presentationml.presentation", s => IsOfficeDocument(s, "ppt/")),
        };

    public static string AllowedExtensions { get; } = string.Join(", ", Formats.Keys.Select(e => e[1..].ToUpperInvariant()));

    /// <summary>Returns null when the format is not allowed or the content does not match the name.</summary>
    public static string? FindContentType(string fileName, Stream content) =>
        Formats.TryGetValue(Path.GetExtension(fileName), out var format) && format.Matches(content)
            ? format.ContentType
            : null;

    /// <summary>
    /// The name as people will see it: no folders, no characters that disturb a header or reverse the
    /// reading direction, and short enough to keep its extension. Returns null when nothing usable is left.
    /// </summary>
    public static string? CleanFileName(string? fileName)
    {
        var name = new StringBuilder();

        foreach (var rune in (fileName ?? "").Split('/', '\\')[^1].EnumerateRunes())
        {
            // Rune turns a broken surrogate into U+FFFD, which is dropped with the rest.
            if (Rune.GetUnicodeCategory(rune) is not (
                    System.Globalization.UnicodeCategory.Control
                    or System.Globalization.UnicodeCategory.Format
                    or System.Globalization.UnicodeCategory.LineSeparator
                    or System.Globalization.UnicodeCategory.ParagraphSeparator)
                && rune != Rune.ReplacementChar
                && !"\"<>:|?*".Contains(rune.ToString(), StringComparison.Ordinal))
            {
                name.Append(rune);
            }
        }

        var clean = name.ToString().Trim();
        var extension = Path.GetExtension(clean);
        var stem = Path.GetFileNameWithoutExtension(clean).Trim();

        if (stem.Length == 0 || extension.Length < 2)
        {
            return null;
        }

        var room = TicketAttachment.FileNameMaxLength - extension.Length;

        if (stem.Length > room)
        {
            // Cutting between the halves of an emoji would leave a character that cannot be stored.
            stem = stem[..(room > 0 && char.IsHighSurrogate(stem[room - 1]) ? room - 1 : Math.Max(room, 0))];
        }

        return stem.Length == 0 ? null : stem + extension;
    }

    private static bool StartsWith(Stream stream, ReadOnlySpan<byte> signature, int offset = 0)
    {
        stream.Position = offset;
        Span<byte> start = stackalloc byte[16];
        var read = stream.ReadAtLeast(start[..signature.Length], signature.Length, throwOnEndOfStream: false);
        return read == signature.Length && start[..read].SequenceEqual(signature);
    }

    /// <summary>
    /// Text has no signature, but binary formats contain zero bytes and text does not. UTF-16, which some
    /// Windows tools write, does, and is recognised by its byte order mark. The encoding is not checked:
    /// spreadsheets still export CSV in local code pages.
    /// </summary>
    private static bool IsText(Stream stream)
    {
        if (StartsWith(stream, [0xFF, 0xFE]) || StartsWith(stream, [0xFE, 0xFF]))
        {
            return true;
        }

        stream.Position = 0;
        var buffer = new byte[81_920];
        int read;

        while ((read = stream.Read(buffer)) > 0)
        {
            if (buffer.AsSpan(0, read).Contains((byte)0))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// An Office document is a ZIP archive. Only its table of contents is read, so nothing is unpacked. A
    /// document with macros is refused even under a harmless extension.
    /// </summary>
    private static bool IsOfficeDocument(Stream stream, string folder)
    {
        if (!StartsWith(stream, Zip))
        {
            return false;
        }

        try
        {
            stream.Position = 0;
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            var names = archive.Entries.Select(e => e.FullName).ToList();

            return names.Contains("[Content_Types].xml")
                && names.Exists(n => n.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
                && !names.Exists(n => n.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase));
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }
}
