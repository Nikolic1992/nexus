using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Nexus.Application.Interfaces;

namespace Nexus.Infrastructure.Files;

public sealed class FileStorageOptions
{
    public const string SectionName = "FileStorage";

    /// <summary>
    /// An absolute path. Development falls back to a folder in the user's profile. Everywhere else it is
    /// required, because a container's own disk disappears with the container.
    /// </summary>
    public string RootPath { get; set; } = "";
}

/// <summary>
/// Keeps attachments in a folder. On a server that folder has to be a persistent volume shared by all
/// instances. An object store can replace this class behind the same interface (ADR 0008).
/// </summary>
internal sealed partial class LocalFileStorage(IOptions<FileStorageOptions> options) : IFileStorage
{
    public async Task SaveAsync(string key, Stream content, CancellationToken cancellationToken)
    {
        var path = PathOf(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // CreateNew: an existing file is never overwritten, whatever the key.
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81_920, useAsync: true);
        await content.CopyToAsync(file, cancellationToken);
    }

    public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            return Task.FromResult<Stream?>(
                new FileStream(PathOf(key), FileMode.Open, FileAccess.Read, FileShare.Read, 81_920, useAsync: true));
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return Task.FromResult<Stream?>(null);
        }
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        var path = PathOf(key);

        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    /// <summary>Spread over 256 folders, because very large folders are slow to work with.</summary>
    private string PathOf(string key) => WellFormedKey().IsMatch(key)
        ? Path.Combine(options.Value.RootPath, key[..2], key)
        : throw new ArgumentException("Not a storage key.", nameof(key));

    [GeneratedRegex(@"\A[0-9a-f]{32}\z")]
    private static partial Regex WellFormedKey();
}
