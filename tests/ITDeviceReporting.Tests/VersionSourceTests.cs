using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>
/// Guards the single version source: only &lt;Version&gt; in Directory.Build.props may carry a literal
/// product version. Build scripts, the installer and the app manifest must derive from it or stay neutral.
/// </summary>
public sealed class VersionSourceTests
{
    [Fact]
    public void DirectoryBuildPropsDerivesAssemblyAndFileVersionFromVersion()
    {
        XDocument props = XDocument.Load(Path.Combine(FindRepoRoot(), "Directory.Build.props"));

        Assert.Equal("$(Version).0", props.Descendants("AssemblyVersion").Single().Value.Trim());
        Assert.Equal("$(Version).0", props.Descendants("FileVersion").Single().Value.Trim());
    }

    [Fact]
    public void PublishScriptHasNoHardCodedReleaseVersion()
    {
        string script = File.ReadAllText(Path.Combine(FindRepoRoot(), "build", "publish.ps1"));

        Assert.DoesNotMatch(new Regex(@"\$ReleaseVersion\s*=\s*['""]\d"), script);
        Assert.Contains("Directory.Build.props", script, StringComparison.Ordinal);
    }

    [Fact]
    public void InstallerScriptHasNoFallbackVersion()
    {
        string iss = File.ReadAllText(Path.Combine(FindRepoRoot(), "build", "installer.iss"));

        Assert.DoesNotMatch(new Regex(@"#define\s+MyAppVersion\s+""\d"), iss);
        Assert.Contains("#error", iss, StringComparison.Ordinal);
    }

    [Fact]
    public void AppManifestDoesNotCarryAStaleProductVersion()
    {
        XDocument manifest = XDocument.Load(Path.Combine(FindRepoRoot(), "src", "Application", "app.manifest"));
        XNamespace asmV1 = "urn:schemas-microsoft-com:asm.v1";

        string identityVersion = manifest.Root!.Element(asmV1 + "assemblyIdentity")!.Attribute("version")!.Value;

        Assert.Equal("1.0.0.0", identityVersion);
    }

    private static string FindRepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root (Directory.Build.props) not found.");
    }
}
