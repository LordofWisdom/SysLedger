using System.IO.Compression;
using System.Net.NetworkInformation;
using System.Text.Json;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using ITDeviceReporting.Security;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Xunit;

namespace ITDeviceReporting.Tests;

public sealed class V094ImprovementsTests
{
    // --- 1. Software Categorizer & Inventory Aggregation (§2.5) ---

    [Theory]
    [InlineData("Google Chrome", "Google LLC", SoftwareCategorizer.CatBrowsers)]
    [InlineData("Mozilla Firefox (x64 en-US)", "Mozilla", SoftwareCategorizer.CatBrowsers)]
    [InlineData("CrowdStrike Windows Sensor", "CrowdStrike, Inc.", SoftwareCategorizer.CatSecurity)]
    [InlineData("Microsoft 365 Apps for enterprise", "Microsoft Corporation", SoftwareCategorizer.CatOffice)]
    [InlineData("Microsoft Visual Studio Code", "Microsoft Corporation", SoftwareCategorizer.CatDevelopment)]
    [InlineData("TeamViewer", "TeamViewer Germany GmbH", SoftwareCategorizer.CatRemoteAccess)]
    [InlineData("WireGuard", "WireGuard LLC", SoftwareCategorizer.CatRemoteAccess)]
    [InlineData("Wireshark 4.4.0 64-bit", "The Wireshark developer community", SoftwareCategorizer.CatNetworkTools)]
    [InlineData("NVIDIA Graphics Driver 560.94", "NVIDIA Corporation", SoftwareCategorizer.CatDriversUtilities)]
    [InlineData("PostgreSQL 16", "PostgreSQL Global Development Group", SoftwareCategorizer.CatDatabase)]
    [InlineData("Docker Desktop", "Docker Inc.", SoftwareCategorizer.CatVirtualization)]
    [InlineData("Windows Subsystem for Linux", "Microsoft Corporation", SoftwareCategorizer.CatVirtualization)]
    [InlineData("Windows Terminal", "Microsoft Corporation", SoftwareCategorizer.CatOperatingSystem)]
    [InlineData("Custom Internal ERP Client", "Contoso Corp", SoftwareCategorizer.CatOther)]
    public void SoftwareCategorizerMapsStandardCategoriesAccurately(string name, string publisher, string expectedCategory)
    {
        string actual = SoftwareCategorizer.Categorize(name, publisher);
        Assert.Equal(expectedCategory, actual);
    }

    [Fact]
    public void SoftwareCategorizerBuildSummaryProducesConsistentTotalsAndArchBreakdown()
    {
        var apps = new List<InstalledSoftwareInfo>
        {
            new() { Name = "Google Chrome", Publisher = "Google LLC", Version = "131.0", Architecture = "64-bit", Scope = "System", Category = SoftwareCategorizer.CatBrowsers },
            new() { Name = "Visual Studio Code", Publisher = "Microsoft", Version = "1.95", Architecture = "64-bit", Scope = "User", Category = SoftwareCategorizer.CatDevelopment },
            new() { Name = "Legacy ERP", Publisher = "Contoso", Version = "", Architecture = "32-bit", Scope = "System", Category = SoftwareCategorizer.CatOther },
            new() { Name = "User Utility", Publisher = "Contoso", Version = "2.1", Architecture = "", Scope = "User", Category = SoftwareCategorizer.CatDriversUtilities }
        };

        SoftwareInventorySummary summary = SoftwareCategorizer.BuildSummary(apps);

        Assert.Equal(4, summary.TotalCount);
        Assert.Equal(3, summary.UniquePublisherCount);
        Assert.Equal(3, summary.WithVersionCount);
        Assert.Equal(2, summary.Count64Bit);
        Assert.Equal(1, summary.Count32Bit);
        Assert.Equal(1, summary.CountUnknownArch);
        Assert.Equal(2, summary.SystemScopeCount);
        Assert.Equal(2, summary.UserScopeCount);
        Assert.Equal(4, summary.CategoryCounts.Values.Sum());
    }

    // --- 2. Multi-Source Device Serial Number Verification (§2.6) ---

    [Fact]
    public void SerialNumberVerifierMatchingPrimarySourcesReturnsVerified()
    {
        SerialVerificationResult res = SerialNumberVerifier.Verify(
        [
            new() { Source = "Win32_BIOS", RawValue = "PF4X9012-DEMO", QuerySucceeded = true, IsPrimarySystemSource = true },
            new() { Source = "Win32_ComputerSystemProduct", RawValue = "PF4X9012-DEMO", QuerySucceeded = true, IsPrimarySystemSource = true },
            new() { Source = "Win32_BaseBoard", RawValue = "L1HF34B0199", QuerySucceeded = true, IsPrimarySystemSource = false }
        ]);

        Assert.Equal(SerialVerificationStatus.Verified, res.Status);
        Assert.Equal("PF4X9012-DEMO", res.ResolvedSerial);
        Assert.Contains("Win32_BIOS", res.PrimarySource);
        Assert.Contains("Win32_ComputerSystemProduct", res.PrimarySource);
        Assert.Equal(DataReliability.Verified, SerialNumberVerifier.MapToDataReliability(res.Status));
    }

    [Fact]
    public void SerialNumberVerifierSinglePrimarySourceReturnsDetected()
    {
        SerialVerificationResult res = SerialNumberVerifier.Verify(
        [
            new() { Source = "Win32_BIOS", RawValue = "5CG1234567", QuerySucceeded = true, IsPrimarySystemSource = true },
            new() { Source = "Win32_ComputerSystemProduct", RawValue = "Default string", QuerySucceeded = true, IsPrimarySystemSource = true }
        ]);

        Assert.Equal(SerialVerificationStatus.Detected, res.Status);
        Assert.Equal("5CG1234567", res.ResolvedSerial);
        Assert.Equal("Win32_BIOS", res.PrimarySource);
    }

    [Fact]
    public void SerialNumberVerifierConflictingPrimarySourcesFlagsConflictWithoutFabrication()
    {
        SerialVerificationResult res = SerialNumberVerifier.Verify(
        [
            new() { Source = "Win32_BIOS", RawValue = "SN-ALPHA-001", QuerySucceeded = true, IsPrimarySystemSource = true },
            new() { Source = "Win32_ComputerSystemProduct", RawValue = "SN-BETA-999", QuerySucceeded = true, IsPrimarySystemSource = true }
        ]);

        Assert.Equal(SerialVerificationStatus.Conflicting, res.Status);
        Assert.Equal("SN-ALPHA-001", res.ResolvedSerial);
        Assert.Contains("SN-ALPHA-001", res.ConflictSummary);
        Assert.Contains("SN-BETA-999", res.ConflictSummary);
        Assert.Equal(DataReliability.Conflicting, SerialNumberVerifier.MapToDataReliability(res.Status));
    }

    [Fact]
    public void SerialNumberVerifierAllPlaceholdersReturnsInvalidPlaceholderAndEmptySerial()
    {
        SerialVerificationResult res = SerialNumberVerifier.Verify(
        [
            new() { Source = "Win32_BIOS", RawValue = "To Be Filled By O.E.M.", QuerySucceeded = true, IsPrimarySystemSource = true },
            new() { Source = "Win32_ComputerSystemProduct", RawValue = "00000000", QuerySucceeded = true, IsPrimarySystemSource = true },
            new() { Source = "Win32_BaseBoard", RawValue = "Default string", QuerySucceeded = true, IsPrimarySystemSource = false }
        ]);

        Assert.Equal(SerialVerificationStatus.InvalidPlaceholder, res.Status);
        Assert.Equal(string.Empty, res.ResolvedSerial);
    }

    [Fact]
    public void SerialNumberVerifierEmptyReadingsReturnsMissing()
    {
        SerialVerificationResult res = SerialNumberVerifier.Verify(
        [
            new() { Source = "Win32_BIOS", RawValue = "", QuerySucceeded = true, IsPrimarySystemSource = true },
            new() { Source = "Win32_ComputerSystemProduct", RawValue = "   ", QuerySucceeded = true, IsPrimarySystemSource = true }
        ]);

        Assert.Equal(SerialVerificationStatus.Missing, res.Status);
        Assert.Equal(string.Empty, res.ResolvedSerial);
    }

    [Fact]
    public void SerialNumberVerifierAllQueriesFailedReturnsUnavailable()
    {
        SerialVerificationResult res = SerialNumberVerifier.Verify(
        [
            new() { Source = "Win32_BIOS", RawValue = "", QuerySucceeded = false, IsPrimarySystemSource = true, Error = "Access denied" }
        ]);

        Assert.Equal(SerialVerificationStatus.Unavailable, res.Status);
        Assert.Equal(string.Empty, res.ResolvedSerial);
    }

    // --- 3. Enhanced Network Adapter Classifier (§2.7) ---

    [Fact]
    public void NetworkAdapterClassifierDistinguishesPhysicalVirtualAndVpn()
    {
        var eth = NetworkAdapterClassifier.Classify("Ethernet", "Intel(R) Ethernet Controller I225-V", NetworkInterfaceType.Ethernet);
        Assert.Equal(("Physical", "Ethernet", false, false), eth);

        var wifi = NetworkAdapterClassifier.Classify("Wi-Fi", "Intel(R) Wi-Fi 6E AX211 160MHz", NetworkInterfaceType.Wireless80211);
        Assert.Equal(("Physical", "Wi-Fi", false, false), wifi);

        var vpn = NetworkAdapterClassifier.Classify("Corporate VPN", "Cisco AnyConnect Secure Mobility Client Virtual Miniport Adapter", NetworkInterfaceType.Ethernet);
        Assert.Equal(("VPN", "VPN", true, true), vpn);

        var wsl = NetworkAdapterClassifier.Classify("vEthernet (WSL)", "Hyper-V Virtual Ethernet Adapter", NetworkInterfaceType.Ethernet);
        Assert.Equal(("Virtual", "Virtual", true, false), wsl);
    }

    [Fact]
    public void NetworkAdapterClassifierSplitsIpv4AndIpv6Cleanly()
    {
        (string v4, string v6) = NetworkAdapterClassifier.SplitIpVersions(["10.20.4.42", "fe80::1a2b:3c4d:5e6f", "192.168.1.50"]);
        Assert.Equal("10.20.4.42, 192.168.1.50", v4);
        Assert.Equal("fe80::1a2b:3c4d:5e6f", v6);
    }

    // --- 4. One-Page Summary Report: Technician Physical Condition & Signature (§2.4) ---

    [Theory]
    [InlineData("tr-TR", "Fiziksel Durum:", "Teknisyen Adı:", "İmza:")]
    [InlineData("en-US", "Physical Condition:", "Technician Name:", "Signature:")]
    public void OnePageSummaryIncludesTechnicianPhysicalConditionAndSignatureStrictlyOnePagePdf(
        string langCode, string expectedCond, string expectedTech, string expectedSig)
    {
        var loc = new JsonLocalizer(langCode);
        FullDeviceReport report = BuildSyntheticReport(langCode, "Workgroup");
        report.Mode = ReportMode.OnePageSummary;

        var htmlGen = new HtmlReportGenerator();
        string html = htmlGen.BuildOnePageSummaryHtml(report, loc);
        Assert.Contains(expectedCond, html);
        Assert.Contains(expectedTech, html);
        Assert.Contains(expectedSig, html);

        string tempDir = Path.Combine(Path.GetTempPath(), "SysLedgerTest_OnePage_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempDir);
        try
        {
            string pdfPath = Path.Combine(tempDir, "onepage.pdf");
            var pdfGen = new PdfReportGenerator(htmlGen);
            string generated = pdfGen.Generate(report, loc, pdfPath);

            Assert.True(File.Exists(generated));
            Assert.True(PdfReportGenerator.IsValidPdfFile(generated));

            using PdfDocument pdfDoc = PdfReader.Open(generated, PdfDocumentOpenMode.Import);
            Assert.Equal(1, pdfDoc.PageCount);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { /* ignore */ }
        }
    }

    // --- 5. Developer Mode Structured Logger & Secret Redaction (§3.1, §3.5) ---

    [Fact]
    public void SafeDiagnosticLoggerRedactsSecretsAndRecordsStructuredEventsAndMetrics()
    {
        string tempLogDir = Path.Combine(Path.GetTempPath(), "SysLedgerTest_Logs_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempLogDir);
        try
        {
            var logger = new SafeDiagnosticLogger(tempLogDir) { DebugLoggingEnabled = true };
            logger.Debug("TestModule", "Debug trace with Bearer superSecretToken1234567890 and password=MySecretPass! and C:\\Users\\AliceSmith\\docs", eventId: "DBG_TEST");
            logger.Error("TestModule", "Failure with api_key=ghp_1234567890abcdef123456", new InvalidOperationException("Boom at C:\\Users\\AliceSmith\\file.txt"), eventId: "ERR_TEST");
            logger.RecordMetric("InventoryCollect", 142, succeeded: true);
            logger.RecordWmiQuery(@"root\cimv2", "SELECT * FROM Win32_BIOS", "Device", "BIOS", false, 35, 0, "0x80041003", "Access denied");

            DiagnosticSnapshot snap = logger.GetSnapshot();
            Assert.NotEmpty(snap.SessionCorrelationId);
            Assert.True(snap.Events.Count >= 3);
            Assert.Single(snap.Metrics);
            Assert.Single(snap.WmiQueries);

            string rawLog = File.ReadAllText(logger.LogFilePath);
            string rawEvents = File.ReadAllText(logger.EventsFilePath);

            Assert.DoesNotContain("superSecretToken1234567890", rawLog);
            Assert.DoesNotContain("MySecretPass!", rawLog);
            Assert.DoesNotContain("ghp_1234567890abcdef123456", rawLog);
            Assert.DoesNotContain("AliceSmith", rawLog);
            Assert.DoesNotContain("AliceSmith", rawEvents);
            Assert.Contains("[REDACTED]", rawLog);
        }
        finally
        {
            try { Directory.Delete(tempLogDir, recursive: true); } catch { /* ignore */ }
        }
    }

    // --- 6. Diagnostic Export Center ZIP Structure, Masking & Enterprise Scenarios (§3.2–§3.5, §7) ---

    [Theory]
    [InlineData("Microsoft Entra ID", false, true, false)]
    [InlineData("Domain (corp.example.local)", true, false, false)]
    [InlineData("Workgroup (WORKGROUP)", false, false, false)]
    public void DiagnosticPackageServiceExportsStandardizedMaskedZipAcrossEnterpriseJoinScenarios(
        string joinStatusText, bool isDomain, bool isEntra, bool isWorkplace)
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "SysLedgerTest_DiagZip_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempDir);
        try
        {
            var logger = new SafeDiagnosticLogger(Path.Combine(tempDir, "logs")) { DebugLoggingEnabled = true };
            logger.Info("AppLifecycle", "Session started for diagnostic export test", eventId: "APP_START");
            logger.RecordWmiQuery(@"root\cimv2", "SELECT SerialNumber FROM Win32_BIOS", "Device", "BIOS", true, 18, 1);
            logger.RecordWmiQuery(@"root\CIMV2\Security\MicrosoftTpm", "SELECT * FROM Win32_Tpm", "Security", "TPM", false, 12, 0, "0x80041003", "Access denied");
            logger.RecordMetric("CoreInventory", 210, succeeded: true);

            FullDeviceReport report = BuildSyntheticReport("en-US", joinStatusText, isDomain, isEntra, isWorkplace);
            var svc = new DiagnosticPackageService();

            DiagnosticExportResult res = svc.Export(new DiagnosticExportRequest
            {
                OutputDirectory = tempDir,
                AppVersion = "0.9.4",
                LanguageCode = "en-US",
                IsAdministrator = false,
                RedactSensitiveData = true,
                DeveloperModeEnabled = true,
                VerboseLoggingEnabled = true,
                ConfigurationSummary = new Dictionary<string, object?>
                {
                    ["theme"] = "Light",
                    ["includeInstalledSoftware"] = true
                },
                Report = report,
                Logger = logger
            });

            Assert.True(File.Exists(res.ZipFilePath));
            Assert.StartsWith("SysLedger_Diagnostic_", Path.GetFileName(res.ZipFilePath));
            Assert.EndsWith(".zip", res.ZipFilePath);
            Assert.True(res.Redacted);

            using var zip = ZipFile.OpenRead(res.ZipFilePath);
            var entryNames = zip.Entries.Select(e => e.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);

            string[] requiredEntries =
            [
                "DEVELOPER_SUMMARY.md",
                "diagnostics/logs/app.log",
                "diagnostics/logs/events.jsonl",
                "diagnostics/errors/error_summary.json",
                "diagnostics/errors/errors.txt",
                "diagnostics/exceptions/exceptions.json",
                "diagnostics/performance/metrics.json",
                "diagnostics/wmi/wmi_diagnostics.json",
                "system/operating_system.json",
                "system/hardware_summary.json",
                "system/environment.json",
                "system/device_identity.json",
                "inventory/hardware_inventory.json",
                "inventory/software_inventory.json",
                "inventory/software_inventory.csv",
                "inventory/network_inventory.json",
                "inventory/network_inventory.csv",
                "application/app_version.json",
                "application/configuration_summary.json",
                "application/feature_status.json",
                "application/collection_results.json",
                "reports/report_generation_status.json",
                "metadata/diagnostic_manifest.json",
                "metadata/export_summary.json"
            ];

            foreach (string req in requiredEntries)
            {
                Assert.Contains(req, entryNames);
            }

            // Verify 14-section Markdown report content and strict redaction (zero raw IP/MAC/serial/username leakage!)
            string summaryMd = ReadZipEntry(zip, "DEVELOPER_SUMMARY.md");
            Assert.Contains("## 1. Application Version & Build Context", summaryMd);
            Assert.Contains("## 4. Entra ID / Domain / Workgroup Status", summaryMd);
            Assert.Contains("## 12. Device Serial Number Verification", summaryMd);
            Assert.Contains("## 14. Recommended Investigation & Development Areas", summaryMd);
            // SL-001: the domain name is an organization identifier and is masked; the default WORKGROUP name is kept.
            string expectedJoinText = joinStatusText.Replace("corp.example.local", SensitiveDataMasker.MaskedToken, StringComparison.Ordinal);
            Assert.Contains(expectedJoinText, summaryMd);
            Assert.DoesNotContain("corp.example.local", summaryMd, StringComparison.OrdinalIgnoreCase);

            string deviceIdentityJson = ReadZipEntry(zip, "system/device_identity.json");
            string netJson = ReadZipEntry(zip, "inventory/network_inventory.json");
            Assert.DoesNotContain("PF4X9012-RAWSECRET", deviceIdentityJson);
            Assert.DoesNotContain("CORP\\secret.user", deviceIdentityJson);
            Assert.DoesNotContain("10.20.4.42", netJson);
            Assert.DoesNotContain("AA:BB:CC:DD:EE:11", netJson);

            // Verify live report passed in was NOT mutated by redaction
            Assert.Equal("PF4X9012-RAWSECRET", report.Core.SerialNumber);
            Assert.False(report.IsMasked);

            // Verify manifest JSON is valid and lists SHA-256 hashes
            string manifestJson = ReadZipEntry(zip, "metadata/diagnostic_manifest.json");
            using JsonDocument doc = JsonDocument.Parse(manifestJson);
            Assert.Equal(1, doc.RootElement.GetProperty("schemaVersion").GetInt32());
            Assert.True(doc.RootElement.GetProperty("files").GetArrayLength() >= 20);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { /* ignore */ }
        }
    }

    private static string ReadZipEntry(ZipArchive zip, string path)
    {
        ZipArchiveEntry entry = zip.GetEntry(path) ?? throw new InvalidOperationException($"Missing zip entry: {path}");
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }

    internal static FullDeviceReport BuildSyntheticReport(
        string langCode,
        string joinStatusText,
        bool isDomain = false,
        bool isEntra = false,
        bool isWorkplace = false)
    {
        var apps = new List<InstalledSoftwareInfo>
        {
            new() { Name = "Google Chrome", Publisher = "Google LLC", Version = "131.0.1", InstallDate = "2026-01-10", Architecture = "64-bit", Scope = "System", InstallSource = "HKLM (64-bit)", Category = SoftwareCategorizer.CatBrowsers },
            new() { Name = "Visual Studio Code", Publisher = "Microsoft", Version = "1.95.0", InstallDate = "2026-02-01", Architecture = "64-bit", Scope = "User", InstallSource = "HKCU (User)", Category = SoftwareCategorizer.CatDevelopment, InstallLocation = @"C:\Users\Demo\AppData\Local\Programs\VSCode" },
            new() { Name = "Legacy ERP 32", Publisher = "Contoso", Version = "4.2", InstallDate = "2025-11-12", Architecture = "32-bit", Scope = "System", InstallSource = "HKLM (32-bit)", Category = SoftwareCategorizer.CatOther }
        };

        return new FullDeviceReport
        {
            AppVersion = "0.9.4",
            Mode = ReportMode.Standard,
            LanguageCode = langCode,
            GeneratedAt = DateTimeOffset.Now,
            IsAdministrator = false,
            SoftwareScanEnabled = true,
            ComputerName = "CORP-LT-07",
            TargetUser = "CORP\\secret.user",
            Core = new CoreInventoryData
            {
                DeviceType = "Laptop",
                HardwareBuildType = "OEM System",
                ComputerName = "CORP-LT-07",
                ActiveUser = "CORP\\secret.user",
                Manufacturer = "Lenovo",
                Model = "ThinkPad X1 Carbon Gen 12",
                SerialNumber = "PF4X9012-RAWSECRET",
                SerialVerification = SerialNumberVerifier.Verify(
                [
                    new() { Source = "Win32_BIOS", RawValue = "PF4X9012-RAWSECRET", QuerySucceeded = true, IsPrimarySystemSource = true },
                    new() { Source = "Win32_ComputerSystemProduct", RawValue = "PF4X9012-RAWSECRET", QuerySucceeded = true, IsPrimarySystemSource = true }
                ]),
                SystemUuid = "11223344-5566-7788-99AA-BBCCDDEEFF00",
                Motherboard = "Lenovo 21KC0012US",
                BiosManufacturer = "LENOVO",
                BiosVersion = "N3YET68W (1.33)",
                BiosReleaseDate = "2025-09-12",
                CpuName = "Intel Core Ultra 7 165U",
                CpuCores = 12,
                CpuLogicalProcessors = 14,
                CpuSummary = "Intel Core Ultra 7 165U | 12 Cores / 14 Threads",
                InstalledRamGb = 32,
                TotalRamGb = 31.6,
                FreeRamGb = 18.4,
                RamTotalSummary = "32 GB (31.6 GB usable)",
                RamModulesSummary = "2x 16 GB LPDDR5x 6400 MHz",
                OsCaption = "Microsoft Windows 10 Enterprise",
                OsArchitecture = "64-bit",
                OsDisplayVersion = "22H2",
                OsVersion = "10.0.19045",
                OsBuildNumber = "19045.5131",
                OsSummary = "Microsoft Windows 10 Enterprise 64-bit | 22H2 (Build 19045.5131)",
                PhysicalDisks = [new PhysicalDiskInfo { Model = "Samsung PM9A1", MediaType = "SSD", BusType = "NVMe", SizeGb = 512, SerialNumber = "S64GNE0R123456", HealthStatus = "Healthy", IsSystemDisk = true }],
                LogicalDisks = [new LogicalDiskInfo { DriveLetter = "C:", VolumeName = "Windows", FileSystem = "NTFS", TotalGb = 475.8, FreeGb = 298.4 }],
                NetworkAdapters =
                [
                    new NetworkAdapterInfo
                    {
                        Name = "Wi-Fi",
                        Description = "Intel(R) Wi-Fi 6E AX211 160MHz",
                        AdapterCategory = "Physical",
                        MediaKind = "Wi-Fi",
                        ConnectionStatus = "Connected",
                        MacAddress = "AA:BB:CC:DD:EE:11",
                        IpAddresses = "10.20.4.42",
                        Ipv4Addresses = "10.20.4.42",
                        SubnetMasks = "255.255.255.0 (/24)",
                        DefaultGateway = "10.20.4.1",
                        DnsServers = "10.20.0.10",
                        DhcpEnabled = true,
                        IsUp = true,
                        LinkSpeed = "1.2 Gbps"
                    }
                ],
                Security = new SecuritySummary
                {
                    JoinStatusText = joinStatusText,
                    IsDomainJoined = isDomain,
                    IsEntraIdJoined = isEntra,
                    IsWorkplaceJoined = isWorkplace,
                    SecureBootEnabled = true,
                    SecureBootText = "Enabled",
                    TpmPresent = true,
                    TpmReady = true,
                    TpmText = "Active (v2.0)",
                    BitLockerProtected = true,
                    BitLockerText = "Enabled (Encrypted)",
                    AntivirusActive = true,
                    AntivirusText = "Microsoft Defender (Active)",
                    LicenseText = "Licensed"
                },
                InstalledSoftware = apps,
                SoftwareSummary = SoftwareCategorizer.BuildSummary(apps)
            }
        };
    }
}
