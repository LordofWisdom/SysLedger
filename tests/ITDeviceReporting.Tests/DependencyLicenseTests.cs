using System.Xml.Linq;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>
/// SysLedger is MIT-licensed. PDFsharp 6.5.0 and later moved to an AGPL / commercial dual license and
/// enforces a runtime license check, so an accidental upgrade would change the project's licensing and
/// break PDF generation. This guard keeps PDFsharp on the MIT-licensed 6.2 line until a deliberate decision.
/// </summary>
public sealed class DependencyLicenseTests
{
    private static readonly Version FirstNonMitPdfSharpVersion = new(6, 5, 0);

    [Fact]
    public void PdfSharpStaysOnMitLicensedReleaseLine()
    {
        string csproj = Path.Combine(FindRepoRoot(), "src", "Reporting", "ITDeviceReporting.Reporting.csproj");
        XElement reference = XDocument.Load(csproj)
            .Descendants("PackageReference")
            .Single(e => string.Equals((string?)e.Attribute("Include"), "PDFsharp", StringComparison.OrdinalIgnoreCase));

        Version pinned = Version.Parse((string)reference.Attribute("Version")!);

        Assert.True(pinned < FirstNonMitPdfSharpVersion,
            $"PDFsharp {pinned} is not on the MIT-licensed line (< {FirstNonMitPdfSharpVersion}). See THIRD_PARTY_NOTICES.md before upgrading.");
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
