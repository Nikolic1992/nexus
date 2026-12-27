using FluentValidation;
using Nexus.Application.Identity;

namespace Nexus.Application.Common;

internal static class PersonSearching
{
    public static IRuleBuilderOptions<T, string?> PersonSearch<T>(this IRuleBuilderInitial<T, string?> rule) => rule
        .Must(text => text is null || (text.Length <= 100 && ValidationRules.IsPrintable(text)))
        .WithMessage("Use 100 characters or fewer.");

    /// <summary>Compared in upper case because the stored, normalised address is. EF Core escapes wildcards.</summary>
    public static IQueryable<ApplicationUser> Matching(this IQueryable<ApplicationUser> users, string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return users;
        }

        var text = search.Trim().ToUpperInvariant();
#pragma warning disable CA1304, CA1311, CA1862 // Translated to SQL, where the culture has no meaning.
        return users.Where(u => u.DisplayName.ToUpper().Contains(text) || u.NormalizedEmail!.Contains(text));
#pragma warning restore CA1304, CA1311, CA1862
    }
}
