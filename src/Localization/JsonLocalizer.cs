using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace ITDeviceReporting.Localization;

public sealed class JsonLocalizer : ILocalizer
{
    public const string TurkishCode = "tr-TR";
    public const string EnglishCode = "en-US";

    private static readonly Dictionary<string, string> ResourceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        [TurkishCode] = "ITDeviceReporting.Localization.Resources.tr-TR.json",
        [EnglishCode] = "ITDeviceReporting.Localization.Resources.en-US.json"
    };

    private Dictionary<string, string> _strings = new(StringComparer.Ordinal);
    private string _languageCode = TurkishCode;
    private CultureInfo _culture = CultureInfo.GetCultureInfo(TurkishCode);

    public JsonLocalizer(string initialLanguageCode = TurkishCode)
    {
        SetLanguage(initialLanguageCode);
    }

    public string LanguageCode => _languageCode;
    public CultureInfo Culture => _culture;
    public event EventHandler? LanguageChanged;

    public static bool IsSupported(string? languageCode) =>
        !string.IsNullOrWhiteSpace(languageCode) && ResourceNames.ContainsKey(languageCode.Trim());

    public static string NormalizeLanguageCode(string? languageCode)
    {
        if (string.IsNullOrWhiteSpace(languageCode))
        {
            return TurkishCode;
        }

        string trimmed = languageCode.Trim();
        if (trimmed.StartsWith("en", StringComparison.OrdinalIgnoreCase))
        {
            return EnglishCode;
        }

        if (trimmed.StartsWith("tr", StringComparison.OrdinalIgnoreCase))
        {
            return TurkishCode;
        }

        return TurkishCode;
    }

    public void SetLanguage(string languageCode)
    {
        string normalized = NormalizeLanguageCode(languageCode);
        _strings = LoadResourceDictionary(normalized);
        _languageCode = normalized;
        _culture = CultureInfo.GetCultureInfo(normalized);
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    public string Get(string key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return string.Empty;
        }

        return _strings.TryGetValue(key, out string? value) ? value : key;
    }

    public string Format(string key, params object[] args)
    {
        string template = Get(key);
        if (args is null || args.Length == 0)
        {
            return template;
        }

        try
        {
            return string.Format(_culture, template, args);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    public IReadOnlyDictionary<string, string> GetAll() => _strings;

    public static Dictionary<string, string> LoadResourceDictionary(string languageCode)
    {
        string normalized = NormalizeLanguageCode(languageCode);
        if (!ResourceNames.TryGetValue(normalized, out string? resourceName))
        {
            throw new InvalidOperationException($"Unsupported language code: {languageCode}");
        }

        Assembly assembly = typeof(JsonLocalizer).Assembly;
        using Stream? stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded localization resource not found: {resourceName}");

        Dictionary<string, string>? parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
        return parsed is null
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : new Dictionary<string, string>(parsed, StringComparer.Ordinal);
    }
}
