using Nexus.Domain.Exceptions;

namespace Nexus.Domain.Common;

internal static class Guard
{
    /// <summary>Trims the value and rejects it when it is blank or longer than its column.</summary>
    public static string Text(string? value, int maxLength, string code, string label)
    {
        var trimmed = value?.Trim();

        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException(code, $"{label} is required.");
        }

        return trimmed.Length <= maxLength
            ? trimmed
            : throw new DomainException(code, $"{label} must be {maxLength} characters or fewer.");
    }
}
