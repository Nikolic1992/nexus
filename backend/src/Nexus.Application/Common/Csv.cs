using System.Buffers;
using System.Text;

namespace Nexus.Application.Common;

/// <summary>Writes comma-separated text as RFC 4180 describes it, safe to open in a spreadsheet.</summary>
internal static class Csv
{
    // What makes a spreadsheet read a cell as a formula. The last four are the full-width forms that East
    // Asian versions accept as well.
    private const string FormulaStarts = "=+-@\t\r\n＝＋－＠";

    /// <summary>A semicolon or a tab separates cells in some countries' settings, so they are quoted too.</summary>
    private static readonly SearchValues<char> NeedQuotes = SearchValues.Create(",\";\t\r\n");

    public static string Line(params ReadOnlySpan<string?> cells)
    {
        var line = new StringBuilder();

        for (var i = 0; i < cells.Length; i++)
        {
            line.Append(i == 0 ? "" : ",").Append(Cell(cells[i]));
        }

        return line.Append("\r\n").ToString();
    }

    private static string Cell(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }

        // Spreadsheets skip leading spaces, so what counts is the first character after them.
        var text = FormulaStarts.Contains(value[0]) || FormulaStarts.Contains(value.TrimStart().FirstOrDefault('a'))
            ? $"'{value}"
            : value;

        return text.AsSpan().ContainsAny(NeedQuotes) || text[0] == ' ' || text[^1] == ' '
            ? $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\""
            : text;
    }
}
