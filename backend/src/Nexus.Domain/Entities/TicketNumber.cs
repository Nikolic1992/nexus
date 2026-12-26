using System.Globalization;

namespace Nexus.Domain.Entities;

/// <summary>"NEX-000128". The database stores the number alone.</summary>
public static class TicketNumber
{
    private const string Prefix = "NEX-";

    public static string Format(long number) => string.Create(CultureInfo.InvariantCulture, $"{Prefix}{number:D6}");

    /// <summary>Accepts "NEX-000128", "nex-128", "#128" and "128".</summary>
    public static bool TryParse(string text, out long number)
    {
        var digits = text.Trim();

        if (digits.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            digits = digits[Prefix.Length..];
        }
        else if (digits.StartsWith('#'))
        {
            digits = digits[1..];
        }

        return long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number > 0;
    }
}
