using System.Globalization;
using System.Text.RegularExpressions;
using ITDeviceReporting.Core.Models;

namespace ITDeviceReporting.Core.Services;

/// <summary>Values of one uninstall entry in the registry, as they were read.</summary>
public sealed record UninstallEntry
{
    public string? DisplayName { get; init; }
    public string? QuietDisplayName { get; init; }
    public string? DisplayVersion { get; init; }
    public int? VersionMajor { get; init; }
    public int? VersionMinor { get; init; }
    public string? Publisher { get; init; }
    public string? InstallDate { get; init; }
    public string? InstallLocation { get; init; }
    public string? UninstallString { get; init; }
    public string? DisplayIcon { get; init; }
    public string? ParentKeyName { get; init; }
    public string? ReleaseType { get; init; }
    public bool IsSystemComponent { get; init; }
    public bool IsWindowsInstaller { get; init; }
}

/// <summary>Turns uninstall entries into the program list of a report: what is listed, and which entries are the same program.</summary>
public static partial class SoftwareInventoryRules
{
    /// <summary>The program an entry stands for, or null when Windows does not show it as a program (updates, components).</summary>
    /// <param name="fileArchitecture">What the program file says about itself; empty when it was not read.</param>
    public static InstalledSoftwareInfo? ToProgram(UninstallEntry entry, string scope, string registryArchitecture, string source, string fileArchitecture = "")
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.IsSystemComponent || IsUpdate(entry.ReleaseType)) return null;
        if (!string.IsNullOrWhiteSpace(entry.ParentKeyName) && string.IsNullOrWhiteSpace(entry.UninstallString)) return null;

        string name = Clean(entry.DisplayName ?? entry.QuietDisplayName);
        if (name.Length == 0 || KbOnlyRegex().IsMatch(name)) return null;

        string version = Clean(entry.DisplayVersion);
        if (version.Length == 0 && entry.VersionMajor is > 0 and int major)
        {
            version = entry.VersionMinor is int minor
                ? string.Create(CultureInfo.InvariantCulture, $"{major}.{minor}")
                : major.ToString(CultureInfo.InvariantCulture);
        }

        string publisher = Clean(entry.Publisher);
        return new InstalledSoftwareInfo
        {
            Name = name,
            Version = version,
            Publisher = publisher,
            InstallDate = HardwareValueValidator.NormalizeInstallDate(entry.InstallDate),
            Scope = scope,
            Architecture = ArchitectureOf(entry, name, registryArchitecture, fileArchitecture),
            InstallerType = entry.IsWindowsInstaller ? "MSI" : "EXE",
            InstallSource = source,
            Category = SoftwareCategorizer.Categorize(name, publisher),
            InstallLocation = (entry.InstallLocation ?? string.Empty).Trim()
        };
    }

    /// <summary>
    /// Adds a program, or completes the entry that already stands for it. The 32-bit and the 64-bit edition of a program
    /// are two programs; an entry without architecture or version belongs to the one that has it.
    /// </summary>
    public static void AddOrMerge(IList<InstalledSoftwareInfo> programs, InstalledSoftwareInfo candidate)
    {
        ArgumentNullException.ThrowIfNull(programs);
        ArgumentNullException.ThrowIfNull(candidate);

        List<InstalledSoftwareInfo> sameProgram = programs
            .Where(p => Same(p.Name, candidate.Name) && (p.Architecture.Length == 0 || candidate.Architecture.Length == 0 || Same(p.Architecture, candidate.Architecture)))
            .ToList();

        InstalledSoftwareInfo? existing =
            sameProgram.FirstOrDefault(p => Same(p.Version, candidate.Version) && Same(p.Architecture, candidate.Architecture)) ??
            sameProgram.FirstOrDefault(p => Same(p.Version, candidate.Version)) ??
            (candidate.Version.Length == 0 ? sameProgram.FirstOrDefault() : null);
        if (existing is not null)
        {
            Complete(existing, candidate);
            return;
        }

        if (sameProgram.FirstOrDefault(p => p.Version.Length == 0) is { } versionless)
        {
            programs.Remove(versionless);
            Complete(candidate, versionless);
        }

        programs.Add(candidate);
    }

    /// <summary>
    /// The 32-bit part of the registry says how the installer ran, not what the program is: Chrome, Edge and the x64
    /// Visual C++ packages are registered there. Entries of a user do not say anything. So the name of the program counts
    /// first, then the program file, the registry and the folder. System32 and SysWOW64 say nothing: they hold the
    /// uninstaller of Windows, not the program.
    /// </summary>
    private static string ArchitectureOf(UninstallEntry entry, string name, string registryArchitecture, string fileArchitecture)
    {
        if (Same(registryArchitecture, "64-bit")) return registryArchitecture;
        if (ContainsAny(name, "(x86)", "(32-bit)", " 32-bit")) return "32-bit";
        if (ContainsAny(name, "x64", "(64-bit)", " 64-bit")) return "64-bit";
        if (fileArchitecture.Length > 0) return fileArchitecture;
        if (!string.IsNullOrWhiteSpace(registryArchitecture)) return registryArchitecture;

        string paths = $"{entry.InstallLocation} {entry.UninstallString} {entry.DisplayIcon}";
        if (ContainsAny(paths, "Program Files (x86)")) return "32-bit";
        return ContainsAny(paths, "Program Files\\") ? "64-bit" : string.Empty;
    }

    private static bool IsUpdate(string? releaseType) =>
        ContainsAny(releaseType ?? string.Empty, "Update", "Hotfix", "ServicePack", "Service Pack");

    private static void Complete(InstalledSoftwareInfo target, InstalledSoftwareInfo other)
    {
        target.Version = FirstFilled(target.Version, other.Version);
        target.Publisher = FirstFilled(target.Publisher, other.Publisher);
        target.InstallDate = FirstFilled(target.InstallDate, other.InstallDate);
        target.Architecture = FirstFilled(target.Architecture, other.Architecture);
        target.InstallerType = FirstFilled(target.InstallerType, other.InstallerType);
        target.InstallSource = FirstFilled(target.InstallSource, other.InstallSource);
        target.InstallLocation = FirstFilled(target.InstallLocation, other.InstallLocation);
        if (string.IsNullOrWhiteSpace(target.Category) || Same(target.Category, SoftwareCategorizer.CatOther))
        {
            target.Category = FirstFilled(other.Category, target.Category);
        }
    }

    private static string FirstFilled(string value, string other) => string.IsNullOrWhiteSpace(value) ? other : value;

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    private static bool ContainsAny(string text, params string[] parts) =>
        parts.Any(p => text.Contains(p, StringComparison.OrdinalIgnoreCase));

    private static string Clean(string? value) => SpacesRegex().Replace((value ?? string.Empty).Trim(), " ");

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpacesRegex();

    [GeneratedRegex(@"^KB\d{6,8}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KbOnlyRegex();
}
