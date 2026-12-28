using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.App;

/// <summary>
/// Persists non-sensitive user UI preferences (language, theme, archive folder, optional outputs) locally under %LocalAppData%.
/// </summary>
public sealed class UserPreferences
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string? LanguageCode { get; set; }
    public string? OutputDirectory { get; set; }
    public string Theme { get; set; } = "Light";
    public bool IncludeDocx { get; set; }
    public bool IncludeInstalledSoftware { get; set; } = true;
    public bool MaskSensitiveData { get; set; }
    // Off by default so a fresh install makes no network call at all (offline-first promise).
    // An existing preferences.json keeps whatever value the user saved.
    public bool CheckUpdatesOnStartup { get; set; }
    public bool EnableNetworkProbe { get; set; }
    public bool DeveloperModeEnabled { get; set; }
    public bool VerboseDiagnosticLogging { get; set; }

    // Handover form screen: remembered on this computer only so repeated forms need less typing.
    // The receiving person is never remembered (see PRIVACY.md).
    public string? LastHandoverTemplate { get; set; }
    public string? HandoverTechnicianName { get; set; }
    public string? HandoverTechnicianTitle { get; set; }
    public string? HandoverOrganization { get; set; }
    public string? HandoverDeliveryLocation { get; set; }
    public string? HandoverCommitmentText { get; set; }
    public string? LastInventoryExportFolder { get; set; }

    /// <summary>The report chosen the last time on the home screen.</summary>
    public string? LastReportMode { get; set; }

    /// <summary>Ask Windows for administrator rights before each report. Off by default: a report must not need a password.</summary>
    public bool ReadAsAdministrator { get; set; }

    /// <summary>Version that wrote the settings last. Another value means the program was updated.</summary>
    public string? LastRunVersion { get; set; }

    private SessionOption _software = new();
    private SessionOption _docx = new();
    private SessionOption _masking = new();
    private SessionOption _networkProbe = new();

    // The values that count now. The window uses these; the properties above are what is saved.
    [JsonIgnore]
    public bool IncludeSoftwareNow
    {
        get => _software.Current(IncludeInstalledSoftware);
        set => IncludeInstalledSoftware = _software.Choose(IncludeInstalledSoftware, value);
    }

    [JsonIgnore]
    public bool IncludeDocxNow
    {
        get => _docx.Current(IncludeDocx);
        set => IncludeDocx = _docx.Choose(IncludeDocx, value);
    }

    [JsonIgnore]
    public bool MaskNow
    {
        get => _masking.Current(MaskSensitiveData);
        set => MaskSensitiveData = _masking.Choose(MaskSensitiveData, value);
    }

    [JsonIgnore]
    public bool NetworkProbeNow
    {
        get => _networkProbe.Current(EnableNetworkProbe);
        set => EnableNetworkProbe = _networkProbe.Choose(EnableNetworkProbe, value);
    }

    /// <summary>Report options given at the start count for this session and are not saved.</summary>
    public void UseStartArguments(LaunchArguments launch)
    {
        _software = new SessionOption(launch.IncludeInstalledSoftwareOverride);
        _docx = new SessionOption(launch.IncludeDocx);
        _masking = new SessionOption(launch.MaskSensitiveDataOverride);
        _networkProbe = new SessionOption(launch.EnableNetworkProbe);
    }

    private static string PreferencesFilePath => Path.Combine(UserDataFolder.Root, "preferences.json");

    public static UserPreferences Load()
    {
        try
        {
            string path = PreferencesFilePath;
            if (!File.Exists(path)) return new UserPreferences();
            string json = File.ReadAllText(path, Encoding.UTF8);
            UserPreferences? loaded = ReadOrKeepCopy(path, json);
            if (loaded is null) return new UserPreferences();

            if (!string.IsNullOrWhiteSpace(loaded.LanguageCode) &&
                !loaded.LanguageCode.Equals(JsonLocalizer.TurkishCode, StringComparison.OrdinalIgnoreCase) &&
                !loaded.LanguageCode.Equals(JsonLocalizer.EnglishCode, StringComparison.OrdinalIgnoreCase))
            {
                loaded.LanguageCode = null;
            }

            if (string.IsNullOrWhiteSpace(loaded.Theme) ||
                (!loaded.Theme.Equals("Light", StringComparison.OrdinalIgnoreCase) &&
                 !loaded.Theme.Equals("Dark", StringComparison.OrdinalIgnoreCase)))
            {
                loaded.Theme = "Light";
            }

            return loaded;
        }
        catch (Exception ex)
        {
            App.Logger.Error("Settings", "The settings could not be read; the defaults are used.", ex);
            return new UserPreferences();
        }
    }

    /// <summary>Called once at the start of the window: keeps a copy of the settings before a new version changes them.</summary>
    public void BackUpBeforeFirstRunOf(string version)
    {
        if (LastRunVersion == version) return;
        LastRunVersion = version;
        if (!File.Exists(PreferencesFilePath)) return;
        try
        {
            SettingsBackup.Create(UserDataFolder.Root, version);
        }
        catch (Exception ex)
        {
            App.Logger.Warning("Settings", $"The settings could not be copied before the update ({ex.GetType().Name}).");
        }

        Save();
    }

    /// <summary>Unreadable settings are kept as a copy, because the next save writes the defaults over them.</summary>
    private static UserPreferences? ReadOrKeepCopy(string path, string json)
    {
        try
        {
            return JsonSerializer.Deserialize<UserPreferences>(json);
        }
        catch (JsonException ex)
        {
            App.Logger.Error("Settings", "The settings are damaged; a copy is kept and the defaults are used.", ex);
            File.Copy(path, path + ".damaged", overwrite: true);
            return null;
        }
    }

    public void Save()
    {
        try
        {
            string path = PreferencesFilePath;
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(this, JsonOptions);
            PathSecurity.AtomicWriteAllText(path, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch (Exception ex)
        {
            // Must never block the interface, but the person would lose the change without a trace
            App.Logger.Error("Settings", "The settings could not be saved.", ex);
        }
    }
}
