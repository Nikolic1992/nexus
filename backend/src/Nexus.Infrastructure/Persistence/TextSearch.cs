using System.Text;

namespace Nexus.Infrastructure.Persistence;

/// <summary>What the searches of tickets and articles have in common.</summary>
internal static class TextSearch
{
    /// <summary>
    /// The "simple" configuration does not reduce words to a stem, because people write in more than one
    /// language. Search matches the beginning of a word instead.
    /// </summary>
    public const string Language = "simple";

    /// <summary>
    /// The words of a column. Lower case by Unicode rules: text search itself follows the server's locale, and
    /// one that knows only ASCII would keep "Štampač" and "štampač" apart.
    /// </summary>
    public static string VectorOf(string text) => $"to_tsvector('{Language}', lower({text} COLLATE \"und-x-icu\"))";

    /// <summary>
    /// Turns "vpn 10.4" into "'vpn':* &amp; '10.4':*". Quoting makes PostgreSQL split each part exactly as it
    /// split the stored text, and leaves nothing of the user's input to be read as an operator.
    /// </summary>
    public static string ToPrefixQuery(string text) =>
#pragma warning disable CA1308 // Lower case is what the search column holds.
        Join(" & ", text.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries), _ => "*");
#pragma warning restore CA1308

    /// <param name="separator">An operator of the query language.</param>
    /// <param name="words">In lower case.</param>
    /// <param name="flagsOf">"*" to match beginnings, and "A" to look only where the weight is highest.</param>
    public static string Join(string separator, IEnumerable<string> words, Func<string, string> flagsOf)
    {
        var query = new StringBuilder();

        foreach (var word in words)
        {
            var quoted = word.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "''", StringComparison.Ordinal);
            query.Append(query.Length == 0 ? "" : separator).Append('\'').Append(quoted).Append("':").Append(flagsOf(word));
        }

        return query.ToString();
    }
}
