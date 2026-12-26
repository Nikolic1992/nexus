namespace Nexus.Application.Interfaces;

/// <summary>
/// Where attachment contents live. Keys are random and chosen by the application, so nothing a user typed
/// ever becomes part of a path.
/// </summary>
public interface IFileStorage
{
    Task SaveAsync(string key, Stream content, CancellationToken cancellationToken);

    /// <summary>Returns null when the file is missing.</summary>
    Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken);

    Task DeleteAsync(string key, CancellationToken cancellationToken);
}
