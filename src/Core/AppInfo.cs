using System.Reflection;

namespace ITDeviceReporting.Core;

/// <summary>
/// Single source of truth for the product version shown in the UI, reports, diagnostics and update checks.
/// The value is derived from the assembly version set in Directory.Build.props, so a release only needs
/// one version bump instead of hand-editing string literals across windows and services.
/// </summary>
public static class AppInfo
{
    public const string ProductName = "SysLedger";

    /// <summary>Semantic product version (Major.Minor.Patch), e.g. "0.9.4".</summary>
    public static string Version { get; } = ResolveVersion();

    private static string ResolveVersion()
    {
        Version? v = typeof(AppInfo).Assembly.GetName().Version;
        return v is null ? "0.0.0" : $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
    }
}
