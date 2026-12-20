using System.IO.Compression;
using System.Text.Json;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Security;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>
/// SL-035: a redacted diagnostic package uses the same keyed HOST-xxxxxx alias as masked reports.
/// SL-030: masked IP addresses keep only the first IPv4 octet / first IPv6 group.
/// All values are synthetic.
/// </summary>
public sealed class Sprint02MaskingTests
{
    private const string HostName = "CORP-LT-07";
    private const string DomainName = "corp.example.local";
    private const string TenantName = "Example Holding";
    private const string DomainUser = @"CORP\demo.user";

    private static readonly byte[] FixedKey = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();

    private static FullDeviceReport CreateReport()
    {
        var core = new CoreInventoryData
        {
            ComputerName = HostName,
            ActiveUser = DomainUser,
            Manufacturer = "Dell Inc.",
            Model = "Latitude 7440",
            SerialNumber = "PF4X9012-DEMO",
            OsCaption = "Windows 11 Pro",
        };
        core.Security.JoinStatusText = $"Domain ({DomainName})";
        core.Security.IsDomainJoined = true;
        core.Security.WorkplaceTenantName = TenantName;
        core.NetworkAdapters.Add(new NetworkAdapterInfo
        {
            Description = "Synthetic Ethernet",
            IpAddresses = "10.50.4.42, fd12:3456:789a:1::42",
            DefaultGateway = "10.50.4.1",
            DnsServers = "10.50.0.10",
            MacAddress = "AA:BB:CC:DD:EE:11",
        });

        return new FullDeviceReport
        {
            Mode = ReportMode.Standard,
            LanguageCode = "en-US",
            GeneratedAt = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero),
            ComputerName = HostName,
            TargetUser = DomainUser,
            Core = core,
        };
    }

    private static Dictionary<string, string> ExportDiagnosticZip(FullDeviceReport report, string dir)
    {
        var logger = new SafeDiagnosticLogger(Path.Combine(dir, "logs"));
        logger.Info("Test", $"Synthetic event on {HostName} for {DomainUser} in {DomainName}, serial PF4X9012-DEMO", eventId: "TEST");

        DiagnosticExportResult res = new DiagnosticPackageService().Export(new DiagnosticExportRequest
        {
            OutputDirectory = dir,
            LanguageCode = "en-US",
            RedactSensitiveData = true,
            Report = report,
            Logger = logger,
            MaskAliasKey = FixedKey,
        });

        using ZipArchive zip = ZipFile.OpenRead(res.ZipFilePath);
        return zip.Entries
            .Where(e => !string.IsNullOrEmpty(e.Name))
            .ToDictionary(e => e.FullName, e =>
            {
                using var reader = new StreamReader(e.Open());
                return reader.ReadToEnd();
            });
    }

    private static string ReadComputerName(Dictionary<string, string> entries)
    {
        using JsonDocument doc = JsonDocument.Parse(entries["system/device_identity.json"]);
        return doc.RootElement.GetProperty("computerName").GetString() ?? string.Empty;
    }

    [Fact]
    public void DiagnosticPackageUsesSameAliasAsMaskedReport()
    {
        string dir = Path.Combine(Path.GetTempPath(), "SysLedgerTest_DiagAlias_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            string expectedAlias = SensitiveDataMasker.BuildHostAlias(HostName, FixedKey);

            FullDeviceReport maskedReport = CreateReport();
            SensitiveDataMasker.Apply(maskedReport, FixedKey);
            Assert.Equal(expectedAlias, maskedReport.ComputerName);

            Dictionary<string, string> entries = ExportDiagnosticZip(CreateReport(), dir);

            Assert.Equal(expectedAlias, ReadComputerName(entries));
            string keyHex = Convert.ToHexString(FixedKey);
            foreach ((string name, string text) in entries)
            {
                foreach (string secret in new[] { HostName, DomainName, TenantName, "demo.user", "PF4X9012-DEMO", "10.50.4.42", "AA:BB:CC:DD:EE:11" })
                {
                    Assert.False(text.Contains(secret, StringComparison.OrdinalIgnoreCase), $"'{secret}' leaked in {name}");
                }
                Assert.DoesNotContain(keyHex, text, StringComparison.OrdinalIgnoreCase);
            }
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { /* best effort */ }
        }
    }

    [Fact]
    public void DiagnosticPackageKeepsAliasOfAlreadyMaskedReport()
    {
        string dir = Path.Combine(Path.GetTempPath(), "SysLedgerTest_DiagAlias_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            FullDeviceReport report = CreateReport();
            SensitiveDataMasker.Apply(report, FixedKey);
            string alias = report.ComputerName;

            Dictionary<string, string> entries = ExportDiagnosticZip(report, dir);

            Assert.Equal(alias, ReadComputerName(entries));
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { /* best effort */ }
        }
    }

    [Theory]
    [InlineData("10.50.4.42", "10.*.*.*")]
    [InlineData("192.168.1.10", "192.*.*.*")]
    [InlineData("8.8.8.8", "8.*.*.*")]
    [InlineData("169.254.12.7", "169.*.*.*")]
    [InlineData("not-an-ip", "*.*.*.*")]
    public void MaskIpv4KeepsOnlyFirstOctet(string input, string expected)
    {
        Assert.Equal(expected, SensitiveDataMasker.MaskIpv4(input));
    }

    [Theory]
    [InlineData("fd12:3456:789a:1::42", "fd12:****:****")]
    [InlineData("2001:db8:85a3::8a2e:370:7334", "2001:****:****")]
    [InlineData("fe80::1c2b:3d4e:5f60:7a8b%12", "fe80:****:****")]
    [InlineData("::1", "::****")]
    public void MaskIpv6KeepsOnlyFirstGroup(string input, string expected)
    {
        Assert.Equal(expected, SensitiveDataMasker.MaskIpv6(input));
    }

    [Fact]
    public void MaskIpListMasksMixedList()
    {
        string masked = SensitiveDataMasker.MaskIpList("10.50.4.42, fe80::1c2b:3d4e:5f60:7a8b%12");
        Assert.Equal("10.*.*.*, fe80:****:****", masked);
    }

    [Fact]
    public void MaskedReportHidesSecondOctetAndIpv6Prefix()
    {
        FullDeviceReport report = CreateReport();
        SensitiveDataMasker.Apply(report, FixedKey);

        NetworkAdapterInfo nic = report.Core.NetworkAdapters[0];
        Assert.DoesNotContain("10.50", nic.IpAddresses, StringComparison.Ordinal);
        Assert.DoesNotContain("3456", nic.IpAddresses, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("10.*.*.*", nic.DefaultGateway);
        Assert.Equal("10.*.*.*", nic.DnsServers);
    }
}
