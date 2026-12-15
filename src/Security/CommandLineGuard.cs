namespace ITDeviceReporting.Security;

public sealed class LaunchArguments
{
    public string? LanguageCode { get; init; }
    public string? Mode { get; init; }
    public string? OutputDirectory { get; init; }
    public bool AutoRun { get; init; }
    public bool Silent { get; init; }
    public bool IncludeInstalledSoftware { get; init; }
    public bool? IncludeDocx { get; init; }
    public bool MaskSensitiveData { get; init; }
    public bool ChooseLanguage { get; init; }
}

/// <summary>
/// Whitelist parser and builder for CLI and internal UAC relaunch arguments to prevent command-line injection.
/// </summary>
public static class CommandLineGuard
{
    private static readonly HashSet<string> AllowedLanguages = new(StringComparer.OrdinalIgnoreCase) { "tr-TR", "en-US" };
    private static readonly HashSet<string> AllowedModes = new(StringComparer.OrdinalIgnoreCase) { "Standard", "Advanced", "OnePageSummary" };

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
        bool includeSoftware = false;
        bool? includeDocx = null;
        bool maskSensitive = false;
        bool chooseLang = false;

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
            }
            else if (string.Equals(arg, "--out", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                string candidate = args[++i].Trim();
                if (!string.IsNullOrWhiteSpace(candidate) && candidate.IndexOf('\0') < 0 && candidate.Length <= 260)
                {
                    outputDir = candidate;
                }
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
            else if (string.Equals(arg, "--choose-lang", StringComparison.OrdinalIgnoreCase))
            {
                chooseLang = true;
            }
        }

        return new LaunchArguments
        {
            LanguageCode = lang,
            Mode = mode,
            OutputDirectory = outputDir,
            AutoRun = autoRun,
            Silent = silent,
            IncludeInstalledSoftware = includeSoftware,
            IncludeDocx = includeDocx,
            MaskSensitiveData = maskSensitive,
            ChooseLanguage = chooseLang
        };
    }

    public static IReadOnlyList<string> BuildSafeArgumentList(
        string languageCode,
        string mode,
        string? outputDirectory,
        bool autoRun,
        bool includeInstalledSoftware = false,
        bool? includeDocx = null,
        bool maskSensitiveData = false)
    {
        var list = new List<string>
        {
            "--lang", AllowedLanguages.Contains(languageCode) ? languageCode : "tr-TR",
            "--mode", AllowedModes.Contains(mode) ? mode : "Standard"
        };

        if (!string.IsNullOrWhiteSpace(outputDirectory) && outputDirectory.IndexOf('\0') < 0)
        {
            list.Add("--out");
            list.Add(Path.GetFullPath(outputDirectory));
        }

        if (autoRun) list.Add("--autorun");
        if (includeInstalledSoftware) list.Add("--software");
        if (includeDocx == true) list.Add("--docx");
        else if (includeDocx == false) list.Add("--no-docx");
        if (maskSensitiveData) list.Add("--mask");

        return list;
    }
}
