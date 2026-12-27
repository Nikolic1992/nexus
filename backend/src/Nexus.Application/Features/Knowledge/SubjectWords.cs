namespace Nexus.Application.Features.Knowledge;

/// <summary>
/// Picks the words of a ticket's subject that say what it is about. A search needs every word; a suggestion
/// takes any of them, and "my", "is" and "not working" would then find every article there is.
/// </summary>
internal static class SubjectWords
{
    private const int MaxWords = 12;
    private const int MinLength = 3;

    /// <summary>
    /// English, like the interface. In other languages such words only make a suggestion less exact.
    /// Apostrophes are left out.
    /// </summary>
    private static readonly HashSet<string> Common = new(
        """
        the and for are but not you all any can cant cannot had has have havent her was one our out how who why what when
        where which while with without this that these those there their they them then than from into onto over under
        about after before again still does doesnt dont didnt did isnt arent wont will would could couldnt should may
        might must been being were wasnt its his him she your please help need needs want wants get gets got getting make
        makes some someone something anything every everything just only also more most much very too now new old since
        today yesterday use uses used using work works worked working problem problems issue issues question request
        """.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries),
        StringComparer.Ordinal);

    public static IReadOnlyCollection<string> Of(string subject)
    {
#pragma warning disable CA1308 // Lower case is what the search column holds.
        var words = subject.ToLowerInvariant()
#pragma warning restore CA1308
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(Trim)
            .Where(word => word.Length >= MinLength && !Common.Contains(WithoutApostrophes(word)));

        return [.. words.Distinct(StringComparer.Ordinal).Take(MaxWords)];
    }

    /// <summary>Only at the ends: "wi-fi" and "10.4" are words as they are.</summary>
    private static string Trim(string word)
    {
        var (start, end) = (0, word.Length);

        while (start < end && !char.IsLetterOrDigit(word[start]))
        {
            start++;
        }

        while (end > start && !char.IsLetterOrDigit(word[end - 1]))
        {
            end--;
        }

        return word[start..end];
    }

    private static string WithoutApostrophes(string word) =>
        word.Replace("'", "", StringComparison.Ordinal).Replace("’", "", StringComparison.Ordinal);
}
