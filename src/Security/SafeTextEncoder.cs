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
    /// Escapes XML special characters and strips invalid XML 1.0 control characters.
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
            if (c < 0x20 && c != '\t' && c != '\n' && c != '\r')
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
    /// Formats a CSV cell safely with RFC 4180 quoting and spreadsheet formula injection neutralization.
    /// </summary>
    public static string CsvEscape(string? input)
    {
        string value = (input ?? string.Empty).Replace("\r\n", " | ").Replace("\n", " | ").Replace("\r", " ");
        if (value.Length > 0 && (value[0] == '=' || value[0] == '+' || value[0] == '-' || value[0] == '@'))
        {
            value = "'" + value;
        }

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
