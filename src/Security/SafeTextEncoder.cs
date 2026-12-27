using System.Globalization;
using System.Text;

namespace ITDeviceReporting.Security;

public static class SafeTextEncoder
{
    /// <summary>
    /// Encodes HTML special characters to prevent XSS while preserving UTF-8 characters (including Turkish).
    /// </summary>
    public static string HtmlEncode(string? input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(input.Length + 16);
        foreach (char c in input)
        {
            switch (c)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                case '"': sb.Append("&quot;"); break;
                case '\'': sb.Append("&#39;"); break;
                default:
                    if (!char.IsControl(c) || c == '\r' || c == '\n' || c == '\t')
                    {
                        sb.Append(c);
                    }
                    break;
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Escapes XML special characters and strips invalid XML 1.0 control characters (including U+FFFE / U+FFFF).
    /// </summary>
    public static string XmlEscape(string? input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(input.Length + 16);
        foreach (char c in input)
        {
            if ((c < 0x20 && c != '\t' && c != '\n' && c != '\r') || c == 0xFFFE || c == 0xFFFF)
            {
                continue;
            }

            switch (c)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                case '"': sb.Append("&quot;"); break;
                case '\'': sb.Append("&apos;"); break;
                default: sb.Append(c); break;
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Escapes dynamic text safely for use inside a double-quoted CSS string literal (e.g., @page content: "...").
    /// Strips control/line-break characters and escapes backslashes, quotes, and '&lt;' so CSS/style context cannot be broken.
    /// </summary>
    public static string CssStringEscape(string? input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(input.Length + 8);
        foreach (char c in input)
        {
            if (char.IsControl(c))
            {
                if (c is '\r' or '\n' or '\t') sb.Append(' ');
                continue;
            }

            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '<': sb.Append("\\3c "); break;
                default: sb.Append(c); break;
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Formats a CSV cell safely with RFC 4180 quoting and OWASP spreadsheet formula injection neutralization
    /// (=, +, -, @ and their full-width forms, \t, \r, including after leading whitespace), while preserving pure negative numeric literals (e.g. -5, -12.5).
    /// </summary>
    public static string CsvEscape(string? input)
    {
        string value = (input ?? string.Empty).Replace("\r\n", " | ").Replace("\n", " | ").Replace("\r", " ");
        if (value.Length > 0)
        {
            bool startsWithTab = value[0] == '\t';
            string trimmedStart = value.TrimStart(' ', '\u00A0', '\t');
            bool hasFormulaPrefix = startsWithTab || (trimmedStart.Length > 0 && trimmedStart[0] is '=' or '+' or '-' or '@' or '\uFF1D' or '\uFF0B' or '\uFF0D' or '\uFF20');
            if (hasFormulaPrefix)
            {
                bool isPureNegativeNumber =
                    !startsWithTab &&
                    trimmedStart.Length > 1 &&
                    trimmedStart[0] == '-' &&
                    IsPlainNumber(trimmedStart.Trim());

                if (!isPureNegativeNumber)
                {
                    value = "'" + value;
                }
            }
        }

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    /// <summary>"-12.5" and, from a Turkish report, "-12,5". Such a text cannot be a formula.</summary>
    private static bool IsPlainNumber(string text) =>
        double.TryParse(
            text.Count(c => c is '.' or ',') == 1 ? text.Replace(',', '.') : text,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out _);
}
