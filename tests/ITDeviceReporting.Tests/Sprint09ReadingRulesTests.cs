using System.Net.NetworkInformation;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>Network adapters, installed programs and the join state for the answers Windows can give (SL-009).</summary>
public sealed class Sprint09ReadingRulesTests
{
    [Theory]
    // Real cards: the connection name is chosen by a person and must not change what the hardware is.
    [InlineData("Office VPN", "Intel(R) Ethernet Connection I219-LM", NetworkInterfaceType.Ethernet, @"PCI\VEN_8086&DEV_15FB", "Physical", "Ethernet")]
    [InlineData("Guest Wi-Fi", "Realtek USB GbE Family Controller", NetworkInterfaceType.Ethernet, @"USB\VID_0BDA&PID_8153", "Physical", "Ethernet")]
    [InlineData("Docker", "Intel(R) Wi-Fi 6 AX201 160MHz", NetworkInterfaceType.Wireless80211, @"PCI\VEN_8086&DEV_A0F0", "Physical", "Wi-Fi")]
    // Mobile broadband cards often have "Wireless" in the name.
    [InlineData("Cellular", "Sierra Wireless EM7455 Qualcomm Snapdragon X7 LTE-A", NetworkInterfaceType.Wwanpp, @"USB\VID_1199&PID_9079", "Physical", "Mobile Broadband")]
    [InlineData("Cellular 2", "Example 5G Modem", NetworkInterfaceType.Wwanpp2, null, "Physical", "Mobile Broadband")]
    // Software adapters are still recognized by the connection name when nothing says that they are hardware.
    [InlineData("Corporate VPN", "Example Network Adapter", NetworkInterfaceType.Ethernet, @"ROOT\NET\0000", "VPN", "VPN")]
    [InlineData("Corporate VPN", "Corporate VPN", NetworkInterfaceType.Ppp, null, "VPN", "VPN")]
    [InlineData("vEthernet (Default Switch)", "Hyper-V Virtual Ethernet Adapter", NetworkInterfaceType.Ethernet, @"ROOT\VMS_MP\0000", "Virtual", "Virtual")]
    [InlineData("Ethernet", "Red Hat VirtIO Ethernet Adapter", NetworkInterfaceType.Ethernet, @"PCI\VEN_1AF4&DEV_1041", "Virtual", "Virtual")]
    [InlineData("Office VPN", "", NetworkInterfaceType.Ethernet, @"PCI\VEN_8086&DEV_15FB", "VPN", "VPN")]
    public void AdapterIsClassifiedByWhatItIs(string name, string description, NetworkInterfaceType type, string? pnpId, string category, string media)
    {
        (string actualCategory, string actualMedia, _, _) = NetworkAdapterClassifier.Classify(name, description, type, pnpId);
        Assert.Equal((category, media), (actualCategory, actualMedia));
    }

    [Theory]
    // Short product names inside longer words
    [InlineData("Example Swordfish", "Example Ltd", SoftwareCategorizer.CatOther)]
    [InlineData("Example Reset Tool", "Example Ltd", SoftwareCategorizer.CatOther)]
    [InlineData("Example Cooperation Suite", "Example Ltd", SoftwareCategorizer.CatOther)]
    [InlineData("Example Television Player", "Example Ltd", SoftwareCategorizer.CatOther)]
    [InlineData("Example Projector Control", "Example Ltd", SoftwareCategorizer.CatOther)]
    [InlineData("Ubuntu", "Canonical Group Limited", SoftwareCategorizer.CatOther)]
    [InlineData("Example Client", "Wilhelm Example GmbH", SoftwareCategorizer.CatOther)]
    [InlineData("Goodix Fingerprint Driver", "Goodix", SoftwareCategorizer.CatDriversUtilities)]
    [InlineData("Microsoft Visual C++ 2012 Redistributable (x64) - 11.0.61030", "Microsoft Corporation", SoftwareCategorizer.CatDevelopment)]
    // The products themselves
    [InlineData("Redis 7.4", "Redis Ltd.", SoftwareCategorizer.CatDatabase)]
    [InlineData("RedisInsight", "Example Ltd", SoftwareCategorizer.CatDatabase)]
    [InlineData("Microsoft Word 2016", "Microsoft Corporation", SoftwareCategorizer.CatOffice)]
    [InlineData("Microsoft Visio Professional 2021", "Microsoft Corporation", SoftwareCategorizer.CatOffice)]
    [InlineData("Microsoft Project 2019", "Microsoft Corporation", SoftwareCategorizer.CatOffice)]
    [InlineData("ESET Security", "ESET, spol. s r.o.", SoftwareCategorizer.CatSecurity)]
    [InlineData("Opera Stable 105.0", "Opera Software", SoftwareCategorizer.CatBrowsers)]
    [InlineData("Canon MG3600 series", "Canon Inc.", SoftwareCategorizer.CatDriversUtilities)]
    [InlineData("ELANTECH Touchpad", "ELAN Microelectronic Corp.", SoftwareCategorizer.CatDriversUtilities)]
    [InlineData("KeePassXC", "KeePassXC Team", SoftwareCategorizer.CatSecurity)]
    [InlineData("TigerVNC 1.13", "TigerVNC project", SoftwareCategorizer.CatRemoteAccess)]
    public void ProgramCategoryNeedsTheWholeProductName(string name, string publisher, string category) =>
        Assert.Equal(category, SoftwareCategorizer.Categorize(name, publisher));

    [Theory]
    [InlineData("Physical", "Ethernet", true, "Physical", "Ethernet")]
    [InlineData("Physical", "Ethernet", false, "Virtual", "Ethernet")]
    [InlineData("Physical", "Other", false, "Virtual", "Virtual")]
    public void WindowsCanSayThatAnAdapterIsNotPhysical(string plainCategory, string plainMedia, bool physical, string category, string media)
    {
        NetworkInterfaceType type = plainMedia == "Ethernet" ? NetworkInterfaceType.Ethernet : NetworkInterfaceType.Unknown;
        var plain = NetworkAdapterClassifier.Classify("Connection 1", "Example Adapter", type);
        var stated = NetworkAdapterClassifier.Classify("Connection 1", "Example Adapter", type, null, physical);

        Assert.Equal((plainCategory, plainMedia), (plain.Category, plain.MediaKind));
        Assert.Equal((category, media, !physical, false), stated);
    }

    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, false, true)]
    [InlineData(false, true, true, true)]
    public void OnlyDisconnectedVirtualAdaptersAreLeftOut(bool up, bool isVirtual, bool vpn, bool listed) =>
        Assert.Equal(listed, NetworkAdapterClassifier.IsListed(up, isVirtual, vpn));

    private static readonly UninstallEntry Entry = new() { DisplayName = "Example App", DisplayVersion = "1.0", UninstallString = "uninstall.exe" };

    private static InstalledSoftwareInfo? Read(UninstallEntry entry, string architecture = "") =>
        SoftwareInventoryRules.ToProgram(entry, "User", architecture, "HKCU (User)");

    [Fact]
    public void UpdatesAndComponentsAreNotPrograms()
    {
        Assert.NotNull(Read(Entry));
        Assert.Null(Read(Entry with { IsSystemComponent = true }));
        foreach (string type in new[] { "Security Update", "Update Rollup", "Hotfix", "ServicePack", "Service Pack" })
        {
            Assert.Null(Read(Entry with { ReleaseType = type }));
        }

        Assert.Null(Read(Entry with { ParentKeyName = "Example", UninstallString = null }));
        Assert.NotNull(Read(Entry with { ParentKeyName = "Example" }));
        Assert.Null(Read(Entry with { DisplayName = "KB5031234" }));
        Assert.Null(Read(Entry with { DisplayName = "  " }));
    }

    [Theory]
    [InlineData("1.0", 7, 2, "1.0")]
    [InlineData("  1.0   beta ", null, null, "1.0 beta")]
    [InlineData(null, 7, 2, "7.2")]
    [InlineData(null, 7, null, "7")]
    [InlineData(null, 0, 5, "")]
    [InlineData(null, null, null, "")]
    public void VersionIsTakenFromWhatIsThere(string? display, int? major, int? minor, string version) =>
        Assert.Equal(version, Read(Entry with { DisplayVersion = display, VersionMajor = major, VersionMinor = minor })!.Version);

    [Theory]
    [InlineData("Example App (x64)", @"C:\Program Files (x86)\Example\", null, "64-bit")]
    [InlineData("Example App (32-bit)", null, null, "32-bit")]
    [InlineData("Example App", @"C:\Program Files (x86)\Example\", null, "32-bit")]
    [InlineData("Example App", @"C:\Program Files\Example\", null, "64-bit")]
    [InlineData("Example App", null, @"C:\Windows\System32\msiexec.exe /X{00000000-0000-0000-0000-000000000000}", "")]
    [InlineData("Example App", null, @"C:\Windows\SysWOW64\msiexec.exe /X{00000000-0000-0000-0000-000000000000}", "")]
    [InlineData("Example App", @"C:\Users\Demo User\AppData\Local\Example\", null, "")]
    public void ArchitectureIsNotGuessedFromTheUninstallerOfWindows(string name, string? location, string? uninstall, string architecture)
    {
        UninstallEntry entry = Entry with { DisplayName = name, InstallLocation = location, UninstallString = uninstall };
        Assert.Equal(architecture, Read(entry)!.Architecture);
        // The registry counts unless the program calls itself x64
        Assert.Equal(name.Contains("x64", StringComparison.Ordinal) ? "64-bit" : "32-bit", Read(entry, "32-bit")!.Architecture);
    }

    [Theory]
    // version|architecture of each entry in the order of reading, then the list of the report
    [InlineData("1.0|64-bit;1.0|32-bit", "1.0|64-bit;1.0|32-bit")]
    [InlineData("1.0|64-bit;1.0|64-bit", "1.0|64-bit")]
    [InlineData("1.0|64-bit;1.0|", "1.0|64-bit")]
    [InlineData("1.0|64-bit;1.0|32-bit;1.0|", "1.0|64-bit;1.0|32-bit")]
    [InlineData("1.0|;1.0|32-bit;1.0|32-bit", "1.0|32-bit")]
    [InlineData("|64-bit;1.0|64-bit", "1.0|64-bit")]
    [InlineData("1.0|64-bit;|64-bit", "1.0|64-bit")]
    [InlineData("|64-bit;1.0|32-bit", "|64-bit;1.0|32-bit")]
    [InlineData("1.0|64-bit;2.0|64-bit", "1.0|64-bit;2.0|64-bit")]
    [InlineData("|;|", "|")]
    public void TheSameProgramIsListedOnce(string entries, string expected)
    {
        var programs = new List<InstalledSoftwareInfo>();
        foreach (string[] parts in entries.Split(';').Select(e => e.Split('|')))
        {
            SoftwareInventoryRules.AddOrMerge(programs, new InstalledSoftwareInfo { Name = programs.Count % 2 == 0 ? "Example App" : "EXAMPLE APP", Version = parts[0], Architecture = parts[1] });
        }

        Assert.Equal(expected, string.Join(";", programs.Select(p => $"{p.Version}|{p.Architecture}")));
    }

    [Fact]
    public void MergedEntriesKeepWhatOnlyOneOfThemKnows()
    {
        var programs = new List<InstalledSoftwareInfo>();
        SoftwareInventoryRules.AddOrMerge(programs, new InstalledSoftwareInfo { Name = "Example App", Version = "1.0", Architecture = "64-bit", Scope = "System", InstallerType = "MSI" });
        SoftwareInventoryRules.AddOrMerge(programs, new InstalledSoftwareInfo { Name = "Example App", Publisher = "Example Holding Ltd", InstallDate = "2026-01-02", Scope = "User", InstallerType = "EXE", Category = SoftwareCategorizer.CatOffice });

        InstalledSoftwareInfo app = Assert.Single(programs);
        Assert.Equal(("1.0", "Example Holding Ltd", "2026-01-02", "System", "MSI", SoftwareCategorizer.CatOffice),
            (app.Version, app.Publisher, app.InstallDate, app.Scope, app.InstallerType, app.Category));
    }

    [Theory]
    [InlineData(true, true, false, "Hybrid Joined (corp.example.local + Entra ID)", DataReliability.Verified)]
    [InlineData(true, false, false, "Domain (corp.example.local)", DataReliability.Verified)]
    [InlineData(true, null, false, "Domain (corp.example.local)", DataReliability.Unverified)]
    [InlineData(false, true, false, "Microsoft Entra ID", DataReliability.Verified)]
    [InlineData(null, true, null, "Microsoft Entra ID", DataReliability.Unverified)]
    [InlineData(false, false, false, "Workgroup (corp.example.local)", DataReliability.Verified)]
    [InlineData(false, false, true, "Workgroup (corp.example.local) | Entra ID Registered (Workplace): Example Holding Ltd", DataReliability.Verified)]
    [InlineData(false, false, null, "Workgroup (corp.example.local)", DataReliability.Unverified)]
    [InlineData(null, false, false, "Unverified", DataReliability.Unverified)]
    [InlineData(false, null, true, "Unverified", DataReliability.Unverified)]
    [InlineData(null, null, null, "Unverified", DataReliability.Unverified)]
    public void AnUnreadJoinStateIsNotCalledAWorkgroup(bool? domain, bool? entra, bool? workplace, string text, DataReliability reliability)
    {
        var reading = new JoinReading(domain, entra, workplace, "corp.example.local", "Example Holding Ltd");
        Assert.Equal((text, reliability), JoinStateRules.Describe(reading, new JsonLocalizer("en-US")));
        if (text == "Unverified") Assert.Empty(SensitiveDataMasker.ExtractJoinDomainName(text)); // masking must not take it for a domain
    }

    [Fact]
    public void AnUnreadableReportOrListLeavesATraceInTheLog()
    {
        string root = Directory.CreateTempSubdirectory("SysLedger-sprint09-").FullName;
        try
        {
            var logger = new SafeDiagnosticLogger(Path.Combine(root, "logs"));
            string report = Path.Combine(root, "report.json");
            File.WriteAllText(report, "{ damaged");
            Assert.Null(ReportDiffService.TryLoadJsonReport(report, logger));

            File.WriteAllText(ReportArchiveService.GetIndexPath(root), "{ damaged");
            Assert.Empty(new ReportArchiveService(logger).LoadIndex(root).Reports);

            string log = File.ReadAllText(logger.EventsFilePath);
            Assert.Contains("REPORT_JSON_UNREADABLE", log, StringComparison.Ordinal);
            Assert.Contains("ARCHIVE_INDEX_DAMAGED", log, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
