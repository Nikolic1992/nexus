namespace Nexus.Api.Contracts;

/// <param name="File">One file of up to 10 MB.</param>
/// <param name="CommentId">Adds the file to a message the caller wrote. The message then decides who sees it.</param>
/// <param name="IsInternal">Hides the file from the requester. Ignored together with a comment.</param>
public sealed record AttachmentForm(IFormFile? File, Guid? CommentId = null, bool IsInternal = false);
