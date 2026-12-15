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

    [Fact]
    public void DiskVendorInferenceHandlesNvmePrefixAndSeagateModelCodes()
    {
        Assert.True(HardwareValueValidator.IsGenericDriverManufacturer("NVMe"));
        Assert.True(HardwareValueValidator.IsGenericDriverManufacturer("SCSI"));
        Assert.Equal("Samsung", HardwareValueValidator.InferVerifiedDiskVendor("NVMe Samsung SSD Demo 1TB"));
        Assert.Equal("Seagate", HardwareValueValidator.InferVerifiedDiskVendor("ST1000DM000-DEMO01"));
        Assert.Equal("Western Digital", HardwareValueValidator.InferVerifiedDiskVendor("WDC WD1000DEMO-00AA0"));
        Assert.Equal(string.Empty, HardwareValueValidator.InferVerifiedDiskVendor("GENERIC-OEM-SSD-256G"));
    }

    [Fact]
    public void CustomBuiltSystemDetectionSeparatesRetailBoardsFromSerializedOemLaptops()
    {
        // Retail desktop motherboard with no system serial -> Custom-Built PC
        Assert.True(HardwareValueValidator.IsCustomBuiltSystem("Micro-Star International Co., Ltd.", "MS-0001", "Micro-Star International Co., Ltd. DEMO-BOARD (MS-0001)", ""));
        Assert.True(HardwareValueValidator.IsCustomBuiltSystem("ASUSTeK COMPUTER INC.", "DEMO B760-PLUS", "ASUSTeK DEMO B760-PLUS", "To be filled by O.E.M."));
        // Real OEM laptop/workstation with valid system serial -> OEM System
        Assert.False(HardwareValueValidator.IsCustomBuiltSystem("Dell Inc.", "Latitude 7440", "Dell Inc. 0ABCD1", "CN0123456"));
        Assert.False(HardwareValueValidator.IsCustomBuiltSystem("LENOVO", "21HM002KUS", "LENOVO 21HM002KUS", "PF4ABCDE"));
    }

    [Fact]
    public void StandardReportOmitsSmartColumnAndRendersDashForEmptyNetworkCells()
    {
        var loc = new JsonLocalizer(JsonLocalizer.TurkishCode);
        var gen = new HtmlReportGenerator();
        FullDeviceReport std = CreateStressReport(ReportMode.Standard);
        std.Telemetry = null;
        std.Core.NetworkAdapters.Add(new NetworkAdapterInfo
        {
            Description = "Virtual Host-Only Adapter Demo",
            IpAddresses = "198.51.100.10",
            MacAddress = "02:00:00:00:00:01",
            DefaultGateway = string.Empty,
            DnsServers = string.Empty,
            LinkSpeed = "100 Mbps",
            DhcpEnabled = true
        });

        string html = gen.BuildHtml(std, loc);
        Assert.DoesNotContain(loc.Get("hw.col.smartStatus"), html, StringComparison.Ordinal);
        Assert.DoesNotContain("<code></code>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"muted\">—</span>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void OnePageReportIncludesFiveVolumesAndSelectsSystemDiskSerial()
    {
        var loc = new JsonLocalizer(JsonLocalizer.TurkishCode);
        var gen = new HtmlReportGenerator();
        FullDeviceReport rpt = CreateStressReport(ReportMode.OnePageSummary);
        rpt.Core.PhysicalDisks =
        [
            new PhysicalDiskInfo { Model = "DemoDataDiskA", SerialNumber = "DEMO-DATA-001", MediaType = "SSD", BusType = "SATA", SizeGb = 250, HealthStatus = "Healthy", IsSystemDisk = false },
            new PhysicalDiskInfo { Model = "DemoOsNvmeDiskB", SerialNumber = "DEMO-OS-C001", MediaType = "SSD", BusType = "NVMe", SizeGb = 500, HealthStatus = "Healthy", IsSystemDisk = true }
        ];
        rpt.Core.LogicalDisks =
        [
            new LogicalDiskInfo { DriveLetter = "C:", FileSystem = "NTFS", TotalGb = 500, FreeGb = 200 },
            new LogicalDiskInfo { DriveLetter = "D:", FileSystem = "NTFS", TotalGb = 500, FreeGb = 150 },
            new LogicalDiskInfo { DriveLetter = "E:", FileSystem = "NTFS", TotalGb = 250, FreeGb = 100 },
            new LogicalDiskInfo { DriveLetter = "F:", FileSystem = "NTFS", TotalGb = 1000, FreeGb = 400 },
            new LogicalDiskInfo { DriveLetter = "G:", FileSystem = "NTFS", TotalGb = 2000, FreeGb = 900 }
        ];

        string html = gen.BuildOnePageSummaryHtml(rpt, loc);
        Assert.Contains("G: 900/2000 GB", html, StringComparison.Ordinal);
        Assert.Contains("DEMO-OS-C001", html, StringComparison.Ordinal);
        Assert.Contains(loc.Get("hw.systemDiskSerial"), html, StringComparison.Ordinal);
        Assert.Contains("Sağlıklı (2/2)", html, StringComparison.Ordinal);
    }

    [Fact]
    public void InstalledSoftwareRedesignRendersLargeListInHtmlCsvAndDocxWithoutErrors()
    {
        var loc = new JsonLocalizer(JsonLocalizer.EnglishCode);
        FullDeviceReport rpt = CreateStressReport(ReportMode.Advanced);
        rpt.SoftwareScanEnabled = true;
        rpt.Core.InstalledSoftware = Enumerable.Range(1, 150)
            .Select(i => new InstalledSoftwareInfo
            {
                Name = $"Enterprise Tool {i:000} Very Long Descriptive Name Edition",
                Version = i % 5 == 0 ? string.Empty : $"{i % 10}.{i % 4}.0",
                Publisher = i % 3 == 0 ? "Microsoft Corporation" : (i % 7 == 0 ? string.Empty : $"Vendor {i % 12}"),
                InstallDate = i % 4 == 0 ? string.Empty : "2026-08-15",
                Scope = i % 6 == 0 ? "User" : "System",
                Architecture = i % 2 == 0 ? "64-bit" : "32-bit"
            })
            .ToList();

        string html = new HtmlReportGenerator().BuildHtml(rpt, loc);
        Assert.Contains("id=\"softwareTable\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"softwareSearch\"", html, StringComparison.Ordinal);
        Assert.Contains("Microsoft Corporation", html, StringComparison.Ordinal);
        Assert.Contains("Enterprise Tool 150", html, StringComparison.Ordinal);
        // Findings section must appear before the Software appendix in Advanced mode
        Assert.True(html.IndexOf("id=\"findings\"", StringComparison.Ordinal) < html.IndexOf("id=\"software\"", StringComparison.Ordinal));

        string csv = new CsvReportGenerator().BuildCsv(rpt, loc);
        Assert.Contains("Enterprise Tool 001", csv, StringComparison.Ordinal);
        Assert.Contains("Enterprise Tool 150", csv, StringComparison.Ordinal);

        string tempDocx = Path.Combine(Path.GetTempPath(), $"sysledger_sw_{Guid.NewGuid():N}.docx");
        try
        {
            new DocxReportGenerator().Generate(rpt, loc, tempDocx);
            Assert.True(File.Exists(tempDocx));
            Assert.True(new FileInfo(tempDocx).Length > 1000);
        }
        finally
        {
            if (File.Exists(tempDocx)) File.Delete(tempDocx);
        }
    }

    [Fact]
    public void InstallDateNormalizerHandlesStandardFormatsAndRejectsGarbage()
    {
        Assert.Equal("2026-09-15", HardwareValueValidator.NormalizeInstallDate("20260915"));
        Assert.Equal("2026-09-15", HardwareValueValidator.NormalizeInstallDate("2026-09-15"));
        Assert.Equal("2026-09-15", HardwareValueValidator.NormalizeInstallDate("09/15/2026"));
        Assert.Equal(string.Empty, HardwareValueValidator.NormalizeInstallDate("not-a-date"));
        Assert.Equal(string.Empty, HardwareValueValidator.NormalizeInstallDate("20269999"));
    }

    [Fact]
    public void BrowserIndependentAdvancedPdfRendersDiagnosticsAndTurkishSoftwareCleanly()
    {
        var loc = new JsonLocalizer("tr-TR");
        FullDeviceReport rpt = CreateStressReport(ReportMode.Advanced);
        rpt.SoftwareScanEnabled = true;
        rpt.Telemetry = new HealthTelemetryData
        {
            EventLogWindowDays = 30,
            CriticalEventCount30d = 1,
            ImportantErrorEventCount30d = 2,
            KernelPowerOrBugCheckCount = 1,
            BsodEventCount = 1,
            DiskErrorEventCount = 0,
            WheaErrorEventCount = 0,
            ServiceCrashEventCount = 3,
            DisplayDriverResetCount = 0,
            PendingReboot = true,
            PendingRebootReasons = ["Windows Update"],
            PendingRebootInfo = new PendingRebootDetail
            {
                IsRebootPending = true,
                WindowsUpdate = true,
                PendingFileRenameCount = 2,
                Reasons = ["Windows Update"]
            },
            CrashDumps = new CrashDumpSummary
            {
                MinidumpFolderExists = true,
                MinidumpFolderAccessible = true,
                TotalDumpCount = 1,
                Last30DaysDumpCount = 1,
                LatestDumpTime = DateTimeOffset.Now.AddDays(-5),
                DumpFiles =
                [
                    new CrashDumpFileInfo
                    {
                        FileName = "DEMO-010126-01.dmp",
                        Kind = "Minidump",
                        Timestamp = DateTimeOffset.Now.AddDays(-5),
                        SizeMb = 1.45,
                        WithinLast30Days = true,
                        AnalysisNote = loc.Get("diag.dumpManualNote")
                    }
                ]
            },
            WindowsUpdateStatus = new WindowsUpdateStatusInfo
            {
                LastSuccessfulUpdateDate = DateTimeOffset.Now.AddDays(-12),
                LastSuccessfulUpdateTitle = "KB5000001",
                TotalInstalledKbCount = 4,
                PendingUpdateCount = 0,
                PendingUpdatesReliability = DataReliability.Verified,
                Reliability = DataReliability.Verified,
                RecentInstalledUpdates =
                [
                    new InstalledUpdateInfo { HotFixId = "KB5000001", Description = "Security Update", InstalledOn = "2026-12-01" }
                ]
            },
            RecentImportantEvents =
            [
                new SystemEventRecord
                {
                    Timestamp = DateTimeOffset.Now.AddDays(-5),
                    Level = loc.Get("diag.level.critical"),
                    Source = "Microsoft-Windows-Kernel-Power",
                    EventId = 41,
                    Category = loc.Get("diag.cat.unexpectedShutdown"),
                    MessageSummary = "Synthetic test shutdown event for PDF rendering."
                }
            ]
        };
        rpt.Health = new HealthEvaluator().Evaluate(rpt.Core, rpt.Telemetry, isAdministrator: true, loc);
        rpt.Core.InstalledSoftware =
        [
            new InstalledSoftwareInfo
            {
                Name = "Örnek Kurumsal Uygulama ŞĞÜİÖÇ",
                Version = "2.4.1",
                Publisher = "Sentetik Yazılım A.Ş.",
                InstallDate = "2026-10-01",
                Scope = "System",
                Architecture = "64-bit",
                InstallerType = "MSI"
            }
        ];

        string tempDir = Path.Combine(Path.GetTempPath(), "ITR_AdvNativePdf_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string pdfPath = Path.Combine(tempDir, "advanced.pdf");
            string htmlPath = Path.Combine(tempDir, "advanced.html");

            new HtmlReportGenerator().Generate(rpt, loc, htmlPath);
            new PdfReportGenerator().Generate(rpt, loc, pdfPath);

            Assert.True(PdfReportGenerator.IsValidPdfFile(pdfPath));
            Assert.True(PdfReportGenerator.CountPdfPages(pdfPath) >= 2);

            string html = File.ReadAllText(htmlPath);
            Assert.Contains("id=\"diagnostics\"", html, StringComparison.Ordinal);
            Assert.Contains("DEMO-010126-01.dmp", html, StringComparison.Ordinal);
            Assert.Contains("KB5000001", html, StringComparison.Ordinal);
            Assert.Contains("64-bit", html, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void ReportArchiveBatchDeleteRemovesSelectedPreservesUnselectedAndProtectsOutsideFiles()
    {
        string archiveRoot = Path.Combine(Path.GetTempPath(), "ITR_BatchDel_" + Guid.NewGuid().ToString("N"));
        string outsideFile = Path.Combine(Path.GetTempPath(), "ITR_BatchOut_" + Guid.NewGuid().ToString("N") + ".txt");
        Directory.CreateDirectory(archiveRoot);
        File.WriteAllText(outsideFile, "KEEP");

        try
        {
            ReportArchiveService.EnsureStructure(archiveRoot);
            var svc = new ReportArchiveService();

            for (int i = 1; i <= 3; i++)
            {
                string pdf = Path.Combine(ReportArchiveService.GetPdfDirectory(archiveRoot), $"demo_{i}.pdf");
                string html = Path.Combine(ReportArchiveService.GetHtmlDirectory(archiveRoot), $"demo_{i}.html");
                File.WriteAllText(pdf, "%PDF-1.4\n" + new string('X', 150));
                File.WriteAllText(html, "<html></html>");

                FullDeviceReport r = CreateStressReport(ReportMode.Standard);
                r.Files.ReportId = $"r{i}";
                r.Files.BaseFileName = $"demo_{i}";
                r.Files.PdfPath = pdf;
                r.Files.HtmlPath = i == 2 ? outsideFile : html;
                svc.RegisterReport(archiveRoot, r);
            }

            (int deleted, int notFound) = svc.DeleteReports(archiveRoot, ["r1", "r2", "missing_id"]);
            Assert.Equal(2, deleted);
            Assert.Equal(1, notFound);
            Assert.True(File.Exists(outsideFile));

            ReportArchiveIndex idx = svc.LoadIndex(archiveRoot);
            Assert.Single(idx.Reports);
            Assert.Equal("r3", idx.Reports[0].Id);
        }
        finally
        {
            if (Directory.Exists(archiveRoot)) Directory.Delete(archiveRoot, recursive: true);
            if (File.Exists(outsideFile)) File.Delete(outsideFile);
        }
    }

    [Fact]
    public void UpdateCheckServiceParsesSemVerRejectsUntrustedUrlsAndIgnoresDrafts()
    {
        Assert.True(UpdateCheckService.IsNewerVersion("0.9.2", "v0.9.3"));
        Assert.True(UpdateCheckService.IsNewerVersion("0.9.2", "1.0.0"));
        Assert.False(UpdateCheckService.IsNewerVersion("0.9.2", "v0.9.2"));
        Assert.False(UpdateCheckService.IsNewerVersion("0.9.2", "v0.9.1"));

        string maliciousJson = """
            {
              "tag_name": "v0.9.5",
              "draft": false,
              "published_at": "2026-12-20T12:00:00Z",
              "html_url": "https://evil.example.invalid/phishing",
              "body": "Bug fixes and improvements."
            }
            """;

        UpdateCheckResult res = UpdateCheckService.ParseGitHubReleaseJson(maliciousJson, "0.9.2");
        Assert.True(res.Succeeded);
        Assert.True(res.IsUpdateAvailable);
        Assert.Equal("0.9.5", res.LatestVersion);
        // Must NEVER use untrusted html_url from JSON; always pins official repo
        Assert.Equal("https://github.com/LordofWisdom/SysLedger/releases/tag/v0.9.5", res.ReleasePageUrl);
        Assert.True(ExternalLinkGuard.IsAllowedExternalUrl(res.ReleasePageUrl));
        Assert.False(ExternalLinkGuard.IsAllowedExternalUrl("https://evil.example.invalid/phishing"));

        string draftJson = """{ "tag_name": "v9.9.9", "draft": true }""";
        UpdateCheckResult draftRes = UpdateCheckService.ParseGitHubReleaseJson(draftJson, "0.9.2");
        Assert.True(draftRes.Succeeded);
        Assert.False(draftRes.IsUpdateAvailable);
    }

    [Fact]
    public void HealthEvaluatorCategorizesInsufficientDataAndNewDiagnosticFindings()
    {
        var loc = new JsonLocalizer("tr-TR");
        var evaluator = new HealthEvaluator();

        // 1. Insufficient telemetry coverage -> status category must be "insufficient"
        HealthAnalysisResult emptyRes = evaluator.Evaluate(new CoreInventoryData(), new HealthTelemetryData(), isAdministrator: false, loc);
        Assert.Equal("insufficient", emptyRes.StatusCategoryKey);
        Assert.Equal(loc.Get("health.status.insufficient"), emptyRes.StatusCategoryLabel);

        // 2. Repeated service crashes + stale update (>90d) + recent minidump -> transparent findings
        FullDeviceReport sample = CreateStressReport(ReportMode.Advanced);
        var tel = new HealthTelemetryData
        {
            ServiceCrashEventCount = 4,
            DiskErrorEventCount = 0,
            KernelPowerOrBugCheckCount = 0,
            CrashDumps = new CrashDumpSummary { Last30DaysDumpCount = 2, TotalDumpCount = 2 },
            WindowsUpdateStatus = new WindowsUpdateStatusInfo
            {
                LastSuccessfulUpdateDate = DateTimeOffset.Now.AddDays(-120),
                Reliability = DataReliability.Verified
            },
            UacEnabled = true,
            FirewallDomainEnabled = true,
            FirewallPrivateEnabled = true,
            FirewallPublicEnabled = true
        };
        HealthAnalysisResult diagRes = evaluator.Evaluate(sample.Core, tel, isAdministrator: true, loc);
        Assert.Contains(diagRes.Findings, f => f.Id == "OS-07");
        Assert.Contains(diagRes.Findings, f => f.Id == "OS-08");
        Assert.Contains(diagRes.Findings, f => f.Id == "OS-09");
        Assert.NotEqual("insufficient", diagRes.StatusCategoryKey);
    }
}
