using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using ITDeviceReporting.Security;
using Xunit;

namespace ITDeviceReporting.Tests;

public sealed class HardeningAndSnapshotTests
{
    private static FullDeviceReport CreateStressReport(ReportMode mode)
    {
        var loc = new JsonLocalizer("tr-TR");
        return new FullDeviceReport
        {
            Mode = mode,
            LanguageCode = "tr-TR",
            GeneratedAt = new DateTimeOffset(2026, 12, 14, 15, 0, 0, TimeSpan.FromHours(3)),
            ComputerName = "CORP-WORKSTATION-ENG-99",
            TargetUser = @"CORP\mustafa.gultekin",
            IsAdministrator = true,
            Core = new CoreInventoryData
            {
                DeviceType = loc.Get("chassis.workstation"),
                ComputerName = "CORP-WORKSTATION-ENG-99",
                ActiveUser = @"CORP\mustafa.gultekin",
                Manufacturer = "Hewlett-Packard Enterprise Systems Corporation",
                Model = "ZBook Fury 16 G11 Mobile Workstation PC Ultra Edition",
                SerialNumber = "5CG4099887",
                SystemUuid = "11223344-5566-7788-99AA-BBCCDDEEFF00",
                HardwareBuildType = loc.Get("common.oemSystem"),
                Motherboard = "HP 8C65 KBC Version 39.21.00",
                BiosVersion = "V96 Ver. 01.08.02",
                BiosReleaseDate = "2026-03-18",
                CpuName = "Intel(R) Core(TM) i9-14900HX vPro Enterprise Processor (24C/32T)",
                CpuCores = 24,
                CpuLogicalProcessors = 32,
                CpuSummary = "Intel Core i9-14900HX | 24 Çekirdek / 32 İş Parçacığı",
                InstalledRamGb = 128,
                TotalRamGb = 127.6,
                FreeRamGb = 84.2,
                RamTotalSummary = "128 GB (127.6 GB kullanılabilir)",
                RamModulesSummary = "4x 32 GB DDR5 5600 MHz ECC",
                RamModules = [new RamModuleInfo { CapacityGb = 32, MemoryType = "DDR5", ConfiguredSpeedMhz = 5600 }],
                GpuSummary = "NVIDIA RTX 5000 Ada Generation Laptop GPU (16 GB)",
                Gpus = [new GpuInfo { Name = "NVIDIA RTX 5000 Ada Generation Laptop GPU", VramGb = 16, DriverVersion = "572.60" }],
                MonitorsSummary = "HP DreamColor 16\" 4K | Dell UltraSharp U3223QE | LG UltraFine 27\"",
                ResolutionSummary = "3840 x 2400 @ 120 Hz | 3840 x 2160 @ 60 Hz | 2560 x 1440 @ 60 Hz",
                StorageSummary = "Samsung PM9A1 2048 GB NVMe + WD Black SN850X 2048 GB NVMe",
                SystemDriveSummary = "912.4 GB boş / 1907.2 GB (%47.8)",
                BatterySummary = "%94 | AC Güç Bağlı | Sağlık: %97.5",
                OsCaption = "Microsoft Windows 11 Pro for Workstations",
                OsArchitecture = "64-bit",
                OsDisplayVersion = "25H2",
                OsBuildNumber = "26200.4012",
                OsSummary = "Microsoft Windows 11 Pro for Workstations 64-bit | 25H2",
                OsInstallDate = "2025-10-01",
                LastBootText = "2026-12-14 07:45",
                UptimeText = "0 gün 7 saat 15 dk",
                LogicalDisks =
                [
                    new LogicalDiskInfo { DriveLetter = "C:", TotalGb = 1907, FreeGb = 912.4, FileSystem = "NTFS" },
                    new LogicalDiskInfo { DriveLetter = "D:", TotalGb = 1907, FreeGb = 1420.1, FileSystem = "NTFS" },
                    new LogicalDiskInfo { DriveLetter = "E:", TotalGb = 500, FreeGb = 210.5, FileSystem = "NTFS" },
                    new LogicalDiskInfo { DriveLetter = "F:", TotalGb = 250, FreeGb = 99.2, FileSystem = "NTFS" }
                ],
                PhysicalDisks =
                [
                    new PhysicalDiskInfo { Model = "Samsung PM9A1 NVMe 2TB", MediaType = "SSD", BusType = "NVMe", SizeGb = 2048, SerialNumber = "S677NX0T998877", HealthStatus = "Healthy" }
                ],
                NetworkAdapters =
                [
                    new NetworkAdapterInfo
                    {
                        Description = "Intel(R) Ethernet Connection (17) I219-LM Enterprise Gigabit",
                        IpAddresses = "10.50.12.88",
                        MacAddress = "AA:BB:CC:DD:EE:FF",
                        DefaultGateway = "10.50.12.1",
                        DnsServers = "10.50.0.10, 10.50.0.11",
                        LinkSpeed = "2.5 Gbps",
                        IsUp = true
                    }
                ],
                Security = new SecuritySummary
                {
                    JoinStatusText = "Active Directory Domain (CORP.LOCAL) | Entra ID Hybrid",
                    SecureBootEnabled = true,
                    SecureBootText = loc.Get("common.enabled"),
                    TpmPresent = true,
                    TpmReady = true,
                    TpmText = "TPM 2.0 (Aktif)",
                    BitLockerProtected = true,
                    BitLockerText = loc.Get("common.bitlockerOn"),
                    AntivirusActive = true,
                    AntivirusText = "Windows Defender (Aktif)",
                    LicenseStatusCode = 1,
                    LicenseText = "Etkinleştirildi"
                }
            }
        };
    }

    [Fact]
    public void OnePageStressTestWithLongNamesAndFourPartitionsStillFitsSingleA4Page()
    {
        if (PdfReportGenerator.FindBrowserExecutable() is null) return;

        var loc = new JsonLocalizer("tr-TR");
        FullDeviceReport report = CreateStressReport(ReportMode.OnePageSummary);
        string tempDir = Path.Combine(Path.GetTempPath(), "ITR_Stress1P_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            string htmlPath = Path.Combine(tempDir, "stress.html");
            string pdfPath = Path.Combine(tempDir, "stress.pdf");
            new HtmlReportGenerator().Generate(report, loc, htmlPath);
            new PdfReportGenerator().Generate(report, loc, pdfPath);

            Assert.True(PdfReportGenerator.IsValidPdfFile(pdfPath));
            Assert.Equal(1, PdfReportGenerator.CountPdfPages(pdfPath));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Theory]
    [InlineData(ReportMode.OnePageSummary)]
    [InlineData(ReportMode.Standard)]
    [InlineData(ReportMode.Advanced)]
    public void HtmlSnapshotInvariantsIncludeCspAndKeySections(ReportMode mode)
    {
        var loc = new JsonLocalizer("tr-TR");
        FullDeviceReport report = CreateStressReport(mode);
        if (mode == ReportMode.Advanced)
        {
            report.Peripherals = new PeripheralInventoryData();
            report.Telemetry = new HealthTelemetryData();
            report.Health = new HealthEvaluator().Evaluate(report.Core, report.Telemetry, true, loc);
        }

        string html = new HtmlReportGenerator().BuildHtml(report, loc);
        Assert.Contains("Content-Security-Policy", html);
        Assert.Contains("default-src 'none'", html);
        Assert.Contains("CORP-WORKSTATION-ENG-99", html);
        Assert.DoesNotContain("http://", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("https://", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SensitiveDataMaskerRedactsPiiWhileKeepingTechnicalSpecs()
    {
        FullDeviceReport report = CreateStressReport(ReportMode.Standard);
        SensitiveDataMasker.Apply(report);

        Assert.True(report.IsMasked);
        Assert.Equal(@"CORP\***", report.Core.ActiveUser);
        Assert.DoesNotContain("5CG4099887", report.Core.SerialNumber);
        Assert.Contains("****", report.Core.SerialNumber);
        Assert.DoesNotContain("BBCCDD", report.Core.SystemUuid);
        Assert.Equal("AA:BB:**:**:**:FF", report.Core.NetworkAdapters[0].MacAddress);
        Assert.Equal("10.50.*.*", report.Core.NetworkAdapters[0].IpAddresses);
        Assert.Equal("10.50.*.*", report.Core.NetworkAdapters[0].DefaultGateway);
        Assert.DoesNotContain("S677NX0T998877", report.Core.PhysicalDisks[0].SerialNumber);
        // Technical specs preserved
        Assert.Contains("i9-14900HX", report.Core.CpuName);
        Assert.True(report.Core.Security.BitLockerProtected);
    }

    [Fact]
    public void ProtectedExecutableGuardRejectsUserWritableTempBinaries()
    {
        string fakeExe = Path.Combine(Path.GetTempPath(), $"fake_edge_{Guid.NewGuid():N}.exe");
        File.WriteAllText(fakeExe, "not a real browser");
        try
        {
            Assert.False(PathSecurity.IsTrustedProtectedExecutable(fakeExe));
            string cmdExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe");
            if (File.Exists(cmdExe))
            {
                Assert.True(PathSecurity.IsTrustedProtectedExecutable(cmdExe));
            }
        }
        finally
        {
            if (File.Exists(fakeExe)) File.Delete(fakeExe);
        }
    }

    [Fact]
    public void CommandLineGuardParsesMaskFlag()
    {
        LaunchArguments parsed = CommandLineGuard.Parse(["--mode", "OnePageSummary", "--mask", "--silent"]);
        Assert.True(parsed.MaskSensitiveData);
        Assert.True(parsed.Silent);
    }

    [Fact]
    public void SafeTempCleanupRemovesOnlyStaleFiles()
    {
        string appTemp = Path.Combine(Path.GetTempPath(), "ITDeviceReporting");
        Directory.CreateDirectory(appTemp);
        string staleFile = Path.Combine(appTemp, $"itr_stale_{Guid.NewGuid():N}.html");
        string freshFile = Path.Combine(appTemp, $"itr_fresh_{Guid.NewGuid():N}.html");
        File.WriteAllText(staleFile, "stale");
        File.WriteAllText(freshFile, "fresh");
        File.SetLastWriteTimeUtc(staleFile, DateTime.UtcNow.AddHours(-3));

        try
        {
            SafeTempFile.CleanupStaleTempFiles(TimeSpan.FromHours(1));
            Assert.False(File.Exists(staleFile));
            Assert.True(File.Exists(freshFile));
        }
        finally
        {
            if (File.Exists(staleFile)) File.Delete(staleFile);
            if (File.Exists(freshFile)) File.Delete(freshFile);
        }
    }

    [Fact]
    public void GeneratedTurkishHtmlReportsContainNoMojibake()
    {
        var loc = new JsonLocalizer(JsonLocalizer.TurkishCode);
        var gen = new HtmlReportGenerator();
        string[] mojibakeMarkers = ["Ã‡", "Ã¼", "Ã¶", "Ä±", "ÄŸ", "Ä°", "ÅŸ", "Åž", "Â·", "Â°", "â€”"];

        foreach (ReportMode mode in new[] { ReportMode.OnePageSummary, ReportMode.Standard, ReportMode.Advanced })
        {
            FullDeviceReport rpt = CreateStressReport(mode);
            rpt.Core.Gpus[0].TemperatureC = 43;
            rpt.Telemetry = new HealthTelemetryData
            {
                TestedGateway = "192.168.1.1",
                GatewayPingSuccess = true,
                GatewayPingMs = 1,
                TestedDnsServer = "192.168.1.1",
                DnsTcp53Success = true
            };

            string html = gen.BuildHtml(rpt, loc);
            foreach (string bad in mojibakeMarkers)
            {
                Assert.DoesNotContain(bad, html, StringComparison.Ordinal);
            }

            Assert.Contains("Çekirdek", html, StringComparison.Ordinal);
            Assert.Contains("İş Parçacığı", html, StringComparison.Ordinal);
            if (mode != ReportMode.OnePageSummary)
            {
                Assert.Contains("43 °C", html, StringComparison.Ordinal);
                Assert.Contains("Erişilebilir", html, StringComparison.Ordinal);
            }
        }
    }
}
