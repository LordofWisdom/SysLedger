using System.Globalization;

namespace ITDeviceReporting.Localization;

public interface ILocalizer
{
    string LanguageCode { get; }
    CultureInfo Culture { get; }
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "C#-only interface")]
    string Get(string key);
    string Format(string key, params object[] args);
    IReadOnlyDictionary<string, string> GetAll();
    void SetLanguage(string languageCode);
    event EventHandler? LanguageChanged;
}
