namespace Nexus.Application.Common;

/// <summary>
/// A request field was rejected by a check that needs more than the request itself, such as an email
/// address already being in use. Reaches the client in the same shape as an ordinary validation error.
/// </summary>
public sealed class RequestValidationException(string field, params string[] messages) : Exception("The request is invalid.")
{
    /// <summary>The field as the client names it, in camelCase.</summary>
    public string Field { get; } = field;

    public string[] Messages { get; } = messages;
}
