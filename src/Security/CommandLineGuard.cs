namespace ITDeviceReporting.Security;

public sealed class LaunchArguments
{
    public string? LanguageCode { get; init; }
    public string? Mode { get; init; }
    public string? OutputDirectory { get; init; }
    public bool AutoRun { get; init; }
    public bool Silent { get; init; }
    public bool IncludeInstalledSoftware { get; init; }
    public bool? IncludeInstalledSoftwareOverride { get; init; }
    public bool? IncludeDocx { get; init; }
    public bool MaskSensitiveData { get; init; }
    public bool? MaskSensitiveDataOverride { get; init; }
    public bool? EnableNetworkProbe { get; init; }
    public bool ChooseLanguage { get; init; }

    /// <summary>Folder of saved reports to export as an offline inventory file (--export-inventory).</summary>
    public string? ExportInventorySource { get; init; }

    /// <summary>snipeit, json or both (--format). Null means both.</summary>
    public string? ExportFormat { get; init; }

    /// <summary>JSON file that tells the caller what a run without a window did (--result).</summary>
    public string? ResultFile { get; init; }

    /// <summary>Names of arguments that were not understood. Values are left out: they can contain a path.</summary>
    public IReadOnlyList<string> IgnoredArguments { get; init; } = [];
}

/// <summary>
/// Whitelist parser and builder for CLI and internal UAC relaunch arguments to prevent command-line injection.
/// </summary>
public static class CommandLineGuard
{
    private static readonly HashSet<string> AllowedLanguages = new(StringComparer.OrdinalIgnoreCase) { "tr-TR", "en-US" };
    private static readonly HashSet<string> AllowedModes = new(StringComparer.OrdinalIgnoreCase) { "Standard", "Advanced", "OnePageSummary" };
    private static readonly HashSet<string> AllowedExportFormats = new(StringComparer.OrdinalIgnoreCase) { "snipeit", "json", "both" };

    public static LaunchArguments Parse(string[]? args)
    {
        if (args is null || args.Length == 0)
        {
            return new LaunchArguments();
        }

        string? lang = null;
        string? mode = null;
        string? outputDir = null;
        bool autoRun = false;
        bool silent = false;
        bool? includeSoftware = null;
        bool? includeDocx = null;
        bool? maskSensitive = null;
        bool? enableNetworkProbe = null;
        bool chooseLang = false;
        string? exportSource = null;
        string? exportFormat = null;
        string? resultFile = null;
        var ignored = new List<string>();

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (string.Equals(arg, "--lang", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                string candidate = args[++i].Trim();
                if (AllowedLanguages.Contains(candidate))
                {
                    lang = candidate.Equals("en-US", StringComparison.OrdinalIgnoreCase) ? "en-US" : "tr-TR";
                }
                else ignored.Add("--lang");
            }
            else if (string.Equals(arg, "--mode", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                string candidate = args[++i].Trim();
                if (AllowedModes.Contains(candidate))
                {
                    mode = candidate.Equals("Advanced", StringComparison.OrdinalIgnoreCase)
                        ? "Advanced"
                        : candidate.Equals("OnePageSummary", StringComparison.OrdinalIgnoreCase)
                            ? "OnePageSummary"
                            : "Standard";
                }
                else ignored.Add("--mode");
            }
            else if (string.Equals(arg, "--out", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                string candidate = args[++i].Trim();
                if (!string.IsNullOrWhiteSpace(candidate) && candidate.IndexOf('\0') < 0 && candidate.Length <= 260)
                {
                    outputDir = candidate;
                }
                else ignored.Add("--out");
            }
            else if (string.Equals(arg, "--autorun", StringComparison.OrdinalIgnoreCase))
            {
                autoRun = true;
            }
            else if (string.Equals(arg, "--silent", StringComparison.OrdinalIgnoreCase))
            {
                silent = true;
                autoRun = true;
            }
            else if (string.Equals(arg, "--software", StringComparison.OrdinalIgnoreCase))
            {
                includeSoftware = true;
            }
            else if (string.Equals(arg, "--no-software", StringComparison.OrdinalIgnoreCase))
            {
                includeSoftware = false;
            }
            else if (string.Equals(arg, "--docx", StringComparison.OrdinalIgnoreCase))
            {
                includeDocx = true;
            }
            else if (string.Equals(arg, "--no-docx", StringComparison.OrdinalIgnoreCase))
            {
                includeDocx = false;
            }
            else if (string.Equals(arg, "--mask", StringComparison.OrdinalIgnoreCase))
            {
                maskSensitive = true;
            }
            else if (string.Equals(arg, "--no-mask", StringComparison.OrdinalIgnoreCase))
            {
                maskSensitive = false;
            }
            else if (string.Equals(arg, "--net-probe", StringComparison.OrdinalIgnoreCase))
            {
                enableNetworkProbe = true;
            }
            else if (string.Equals(arg, "--no-net-probe", StringComparison.OrdinalIgnoreCase))
            {
                enableNetworkProbe = false;
            }
            else if (string.Equals(arg, "--choose-lang", StringComparison.OrdinalIgnoreCase))
            {
                chooseLang = true;
            }
            else if (string.Equals(arg, "--export-inventory", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                string candidate = args[++i].Trim();
                if (!string.IsNullOrWhiteSpace(candidate) && candidate.IndexOf('\0') < 0 && candidate.Length <= 260)
                {
                    exportSource = candidate;
                }
                else ignored.Add("--export-inventory");
            }
            else if (string.Equals(arg, "--format", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                string candidate = args[++i].Trim();
                if (AllowedExportFormats.Contains(candidate))
                {
                    exportFormat = candidate.ToUpperInvariant() switch
                    {
                        "SNIPEIT" => "snipeit",
                        "JSON" => "json",
                        _ => "both",
                    };
                }
                else ignored.Add("--format");
            }
            else if (string.Equals(arg, "--result", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                string candidate = args[++i].Trim();
                if (!string.IsNullOrWhiteSpace(candidate) && candidate.IndexOf('\0') < 0 && candidate.Length <= 260)
                {
                    resultFile = candidate;
                }
                else ignored.Add("--result");
            }
            else
            {
                ignored.Add(IsOptionName(arg) ? arg : "(value)");
            }
        }

        return new LaunchArguments
        {
            LanguageCode = lang,
            Mode = mode,
            OutputDirectory = outputDir,
            AutoRun = autoRun,
            Silent = silent,
            IncludeInstalledSoftware = includeSoftware == true,
            IncludeInstalledSoftwareOverride = includeSoftware,
            IncludeDocx = includeDocx,
            MaskSensitiveData = maskSensitive == true,
            MaskSensitiveDataOverride = maskSensitive,
            EnableNetworkProbe = enableNetworkProbe,
            ChooseLanguage = chooseLang,
            ExportInventorySource = exportSource,
            ExportFormat = exportFormat,
            ResultFile = resultFile,
            IgnoredArguments = ignored
        };
    }

    private static bool IsOptionName(string argument) =>
        argument.Length is > 2 and <= 40 && argument.StartsWith("--", StringComparison.Ordinal) &&
        argument.Skip(2).All(c => char.IsAsciiLetter(c) || c == '-');

    public static IReadOnlyList<string> BuildSafeArgumentList(
        string languageCode,
        string mode,
        string? outputDirectory,
        bool autoRun,
        bool includeInstalledSoftware = false,
        bool? includeDocx = null,
        bool maskSensitiveData = false,
        bool? enableNetworkProbe = null)
    {
        var list = new List<string>
        {
            "--lang", AllowedLanguages.Contains(languageCode) ? languageCode : "tr-TR",
            "--mode", AllowedModes.Contains(mode) ? mode : "Standard"
        };

        if (!string.IsNullOrWhiteSpace(outputDirectory) && outputDirectory.IndexOf('\0') < 0)
        {
            string fullOut = Path.GetFullPath(outputDirectory);
            // Strip redundant trailing backslash on non-root paths to avoid Win32 quoting pitfalls
            if (fullOut.Length > 3)
            {
                fullOut = fullOut.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            list.Add("--out");
            list.Add(fullOut);
        }

        if (autoRun) list.Add("--autorun");
        list.Add(includeInstalledSoftware ? "--software" : "--no-software");
        if (includeDocx == true) list.Add("--docx");
        else if (includeDocx == false) list.Add("--no-docx");
        list.Add(maskSensitiveData ? "--mask" : "--no-mask");
        if (enableNetworkProbe == true) list.Add("--net-probe");
        else if (enableNetworkProbe == false) list.Add("--no-net-probe");

        return list;
    }
}
