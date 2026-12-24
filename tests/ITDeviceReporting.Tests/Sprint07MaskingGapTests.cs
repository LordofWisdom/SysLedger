using System.Text.Json;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>
/// Gaps found by an independent review of <see cref="SensitiveDataMasker"/>: values that stayed readable in a masked
/// report, and harmless values that were damaged. All values are synthetic.
/// </summary>
public sealed class Sprint07MaskingGapTests
{
    private const string DomainUser = @"CORP\demo.user";
    private static readonly byte[] Key = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();

    private static string MaskField(string text, string user = DomainUser, string? targetUser = null, Action<FullDeviceReport>? setup = null)
    {
        var report = new FullDeviceReport
        {
            ComputerName = "CORP-LT-07",
            TargetUser = targetUser ?? user,
            Core = new CoreInventoryData { ComputerName = "CORP-LT-07", ActiveUser = user, SerialNumber = "PF4X9012-DEMO" },
        };
        report.Core.StandardFields.Add(new KeyValuePair<string, string>("field", text));
        setup?.Invoke(report);
        SensitiveDataMasker.Apply(report, Key);
        return report.Core.StandardFields[0].Value;
    }

    // ---- Values that must disappear ---------------------------------------------------------------------------

    [Theory]
    [InlineData("User demo.user logged in", "demo.user")]
    [InlineData("Profile of 'DEMO.USER' failed", "demo.user")]
    [InlineData("C:/Users/other.person/AppData/x", "other.person")]
    [InlineData("file:///C:/Users/other.person/x", "other.person")]
    [InlineData(@"C:\\Users\\other.person\\x", "other.person")]
    [InlineData(@"\Device\HarddiskVolume3\Users\other.person\x.exe", "other.person")]
    [InlineData(@"\\FILESRV\Users\other.person\x", "other.person")]
    [InlineData("Mail alex.rivera@example.com now", "alex.rivera")]
    [InlineData("Mail alex.rivera@example.com now", "example.com")]
    [InlineData(@"\\10.50.4.42\FinanceShare", "FinanceShare")]
    [InlineData(@"\\10.50.4.42\FinanceShare", "50.4")]
    [InlineData("connecting...10.50.4.42.", "50.4")]
    [InlineData("route 2001:db8:85a3:1:2:8a2e:370:7334 lost", "85a3")]
    [InlineData("[fe80::1ff:fe23:4567:890a%12]", "4567")]
    public void MaskedFreeTextHidesTheValue(string text, string secret) =>
        Assert.DoesNotContain(secret, MaskField(text), StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void ReportForAnotherUserHidesThatUserToo()
    {
        string masked = MaskField(@"Profile for CORP\other.person and other.person failed", targetUser: @"CORP\other.person");
        Assert.DoesNotContain("other.person", masked, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AccountInMailFormIsHiddenByItsShortNameToo() =>
        Assert.DoesNotContain("demo.user", MaskField("User demo.user logged in", "demo.user@example.com"), StringComparison.OrdinalIgnoreCase);

    [Theory]
    [InlineData("10452")]
    [InlineData("A10452")]
    [InlineData("AB12345")]
    public void ShortIdentifierShowsNothing(string value) => Assert.Equal("****", SensitiveDataMasker.MaskIdentifier(value));

    [Fact]
    public void LongIdentifierKeepsItsEnds() => Assert.Equal("PF********MO", SensitiveDataMasker.MaskIdentifier("PF4X9012-DEMO"));

    [Fact]
    public void InstallLocationOnAShareIsHidden()
    {
        FullDeviceReport report = HandoverTestKit.CreateReport();
        report.Core.InstalledSoftware.Add(new InstalledSoftwareInfo { Name = "Demo App", InstallLocation = @"\\10.50.4.42\FinanceShare\App" });
        SensitiveDataMasker.Apply(report, Key);
        Assert.DoesNotContain("FinanceShare", JsonSerializer.Serialize(report), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(@"C:\Users\other.person\x")]
    [InlineData("C:/Users/other.person/x")]
    [InlineData(@"\Device\HarddiskVolume3\Users\other.person\x")]
    public void DiagnosticLogHidesProfileNames(string path)
    {
        string line = ITDeviceReporting.Security.SafeDiagnosticLogger.SanitizeText("Could not read " + path);
        Assert.DoesNotContain("other.person", line, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("%USERNAME%", line, StringComparison.Ordinal);
    }

    // ---- Values that must stay readable -----------------------------------------------------------------------

    [Theory]
    [InlineData("Last sync 14:32:05")]
    [InlineData("2026-12-24T14:32:05Z")]
    [InlineData("Driver 31.0.101.518")]
    [InlineData("Runtime version 8.0.4.0")]
    [InlineData("Runtime version: 8.0.4.0")]
    [InlineData("Uygulama sürümü 8.0.4.0")]
    [InlineData("OID 1.3.6.1.5.5.7.3.1")]
    [InlineData("std::string")]
    [InlineData("Standard Adapter")]
    public void HarmlessTextIsNotChanged(string text) => Assert.Equal(text, MaskField(text));

    [Fact]
    public void ShortAccountNameDoesNotDamageOtherWords() => Assert.Equal("Standard Adapter", MaskField("Standard Adapter", "ada"));

    [Theory]
    [InlineData(@"CORP-LT-07\user", "User profile service")]
    [InlineData(@"NT AUTHORITY\SYSTEM", "System drive")]
    [InlineData(@"AzureAD\demo.user", "AzureAD joined")]
    public void BuiltInAccountPartsAreNotTreatedAsNames(string user, string text) => Assert.Equal(text, MaskField(text, user));

    [Fact]
    public void KnownBiosVersionStaysReadableButAnAddressDoesNot()
    {
        Assert.Equal("Demo Inc. 1.14.0.2", MaskField("Demo Inc. 1.14.0.2", setup: r => r.Core.BiosVersion = "1.14.0.2"));
        Assert.Equal("Demo Inc. 1.*.*.*", MaskField("Demo Inc. 1.14.0.2"));
        Assert.Equal("Gateway 10.*.*.*", MaskField("Gateway 10.50.4.1", setup: r =>
        {
            r.Core.BiosVersion = "10.50.4.1";
            r.Core.NetworkAdapters.Add(new NetworkAdapterInfo { DefaultGateway = "10.50.4.1" });
        }));
    }

    [Fact]
    public void EverydayDepartmentNameDoesNotDamageHardwareText()
    {
        FullDeviceReport? report = null;
        string text = MaskField("Intel Network Adapter", setup: r =>
        {
            report = r;
            r.Handover = new CorporateHandoverMetadata { Department = "Network", DeliveryLocation = "Office", Notes = "For the Network team, Office" };
            r.Core.NetworkAdapters.Add(new NetworkAdapterInfo { Name = "Office VPN", Description = "Intel Network Adapter" });
        });

        Assert.Equal("Intel Network Adapter", text);
        Assert.Equal("Intel Network Adapter", report!.Core.NetworkAdapters[0].Description);
        Assert.Equal("*** VPN", report.Core.NetworkAdapters[0].Name);
        Assert.Equal("***", report.Handover!.Department);
        Assert.Equal("For the *** team, ***", report.Handover.Notes);
    }

    [Fact]
    public void MaskingTwiceChangesNothingMore()
    {
        FullDeviceReport report = HandoverTestKit.CreateReport();
        report.Handover!.Notes = "alex.rivera@example.com 14:32:05 C:/Users/other.person/x";
        SensitiveDataMasker.Apply(report, Key);
        string once = JsonSerializer.Serialize(report);
        SensitiveDataMasker.Apply(report, Key);
        Assert.Equal(once, JsonSerializer.Serialize(report));
    }

    [Fact]
    public void DamagedPeripheralEntryDoesNotStopMasking()
    {
        FullDeviceReport report = HandoverTestKit.CreateReport();
        report.Peripherals!.Mice.Add(new PeripheralDevice { Model = "Demo Mouse", DeviceId = null! });
        SensitiveDataMasker.Apply(report, Key);
        Assert.True(report.IsMasked);
    }
}
