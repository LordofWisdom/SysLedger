using System.Globalization;

namespace ITDeviceReporting.Reporting;

/// <summary>
/// Upper-cases report labels with the report language's culture.
/// <see cref="string.ToUpperInvariant"/> maps Turkish 'i' to 'I' and keeps 'ı',
/// which produced labels such as "İŞLEMCI" and "ADı" in tr-TR PDFs.
/// </summary>
public static class ReportTextCasing
{
    public static string ToUpperForLanguage(string? text, string? languageCode)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        return text.ToUpper(ResolveCulture(languageCode));
    }

    private static CultureInfo ResolveCulture(string? languageCode)
    {
        if (string.IsNullOrWhiteSpace(languageCode)) return CultureInfo.InvariantCulture;
        try
        {
            return CultureInfo.GetCultureInfo(languageCode, predefinedOnly: true);
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.InvariantCulture;
        }
    }
}
