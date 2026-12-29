using System.Globalization;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.Tests;

/// <summary>Computers of a domain or Entra ID: a domain without a name, a folder on a server, other regions.</summary>
public class CompanyNetworkTests
{
    [Theory]
    [InlineData(true, false, "Domain")]
    [InlineData(true, true, "Hybrid Joined")]
    public void ADomainWithoutANameLeavesNoEmptyBracketsAndNothingToMask(bool domain, bool entra, string expected)
    {
        (string text, _) = JoinStateRules.Describe(new JoinReading(domain, entra, false, " "), new JsonLocalizer("en-US"));
        Assert.Equal(expected, text);
        Assert.Empty(SensitiveDataMasker.ExtractJoinDomainName(text));
    }

    [Fact]
    public void ThePathOnTheServerReachesTheElevatedProgram()
    {
        IReadOnlyList<string> arguments = CommandLineGuard.BuildSafeArgumentList("tr-TR", "Standard", @"\\files.example.test\home\IT Device Reporting\Reports", true, false, false, false, false);
        Assert.Equal(@"\\files.example.test\home\IT Device Reporting\Reports", CommandLineGuard.Parse([.. arguments]).OutputDirectory);
    }

    /// <summary>In these regions Windows counts the years differently: 2026 is 2569 or 1448.</summary>
    [Theory]
    [InlineData("th-TH")]
    [InlineData("ar-SA")]
    public void TheRegionOfWindowsDoesNotChangeTheYear(string region)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        string root = Directory.CreateTempSubdirectory("SysLedger-region-").FullName;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(region);
            var logger = new SafeDiagnosticLogger(Path.Combine(root, "logs"));
            string package = new DiagnosticPackageService().Export(new DiagnosticExportRequest
            {
                OutputDirectory = root,
                LanguageCode = "en-US",
                RedactSensitiveData = true,
                Report = new FullDeviceReport { ComputerName = "CORP-LT-07" },
                Logger = logger,
                MaskAliasKey = new byte[32],
            }).ZipFilePath;
            Assert.Contains($"SysLedger_Diagnostic_{DateTime.Now.Year.ToString(CultureInfo.InvariantCulture)}", Path.GetFileName(package), StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
            Directory.Delete(root, recursive: true);
        }
    }
}
