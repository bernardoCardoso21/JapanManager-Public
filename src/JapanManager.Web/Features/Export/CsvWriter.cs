using System.Text;

namespace JapanManager.Web.Features.Export;

public static class CsvWriter
{
    private static readonly char[] FormulaStarts = ['=', '+', '-', '@', '\t', '\r'];

    private static readonly char[] QuotedChars = [',', '"', '\r', '\n'];

    public static string Text(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }

        return Quote(Array.IndexOf(FormulaStarts, value[0]) >= 0 ? "'" + value : value);
    }

    public static string Row(IEnumerable<string> fields) => string.Join(',', fields) + "\r\n";

    private static string Quote(string value)
    {
        if (value.AsSpan().IndexOfAny(QuotedChars) < 0)
        {
            return value;
        }

        return new StringBuilder(value.Length + 2).Append('"').Append(value.Replace("\"", "\"\"")).Append('"').ToString();
    }
}
