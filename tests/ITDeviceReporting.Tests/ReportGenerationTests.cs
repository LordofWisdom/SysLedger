using System.IO.Compression;
using System.Xml.Linq;
using ITDeviceReporting.Core.Interfaces;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using Xunit;

namespace ITDeviceReporting.Tests;

public sealed class ReportGenerationTests
{
    private sealed class MockCoreCollector : ICoreInventoryCollector
    {
        public Task<CoreInventoryData> CollectAsync(ReportOptions options, ILocalizer loc, IList<CollectionWarning> warnings, CancellationToken ct)
        {
            var data = new CoreInventoryData
            {
                DeviceType = loc.Get("chassis.laptop"),
                ComputerName = "CORP-NB-01",
                ActiveUser = "CORP\\<script>test</script>",
                Manufacturer = "Dell Inc.",
                Model = "Latitude 7440",
                SerialNumber = "SN123456",
                Motherboard = "Dell 0ABC12",
                BiosVersion = "1.14.0",
                BiosReleaseDate = "2026-01-15",
                CpuName = "Intel Core i7-1365U",
                CpuCores = 10,
                CpuLogicalProcessors = 12,
                CpuCurrentLoadPercent = 34,
                CpuSummary = "Intel Core i7-1365U | 10C / 12T",
                TotalRamGb = 32,
                FreeRamGb = 18,
                RamTotalSummary = "32 GB",
                RamModulesSummary = "DIMM1: 16 GB DDR5 | DIMM2: 16 GB DDR5",
                GpuSummary = "Intel Iris Xe Graphics",
                MonitorsSummary = "Dell U2723QE",
                ResolutionSummary = "3840 x 2160 @ 60 Hz",
                StorageSummary = "Samsung PM9A1 1000 GB (SSD/NVMe)",
                SystemDriveSummary = "420 GB free / 950 GB total (44.2%)",
                BatterySummary = "88% | Health: 91%",
                Battery = new BatteryInfo { DesignCapacityMwh = 57000, FullChargeCapacityMwh = 51870, CycleCount = 62 },
                OsCaption = "Microsoft Windows 11 Enterprise",
                OsArchitecture = "64-bit",
                OsDisplayVersion = "24H2",
                OsVersion = "10.0.26100",
                OsBuildNumber = "26100",
                OsSummary = "Microsoft Windows 11 Enterprise 64-bit | 24H2",
                OsInstallDate = "2025-05-10",
                LastBootText = "2026-12-13 08:30",
                Uptime = TimeSpan.FromDays(1),
                UptimeText = "1d 5h",
                LogicalDisks = [new LogicalDiskInfo { DriveLetter = "C:", TotalGb = 950, FreeGb = 420 }],
                PhysicalDisks = [new PhysicalDiskInfo { Model = "Samsung PM9A1", MediaType = "SSD", BusType = "NVMe", SizeGb = 953, HealthStatus = "Healthy" }],
                NetworkAdapters = [new NetworkAdapterInfo { Description = "Intel Wi-Fi 6E", IpAddresses = "10.10.1.25", MacAddress = "AA:BB:CC:DD:EE:FF", DefaultGateway = "10.10.1.1", DnsServers = "10.10.1.2", DhcpEnabled = true, IsUp = true }],
                Security = new SecuritySummary
                {
                    JoinStatusText = "Microsoft Entra ID",
                    IsEntraIdJoined = true,
                    SecureBootEnabled = true,
                    SecureBootText = loc.Get("common.enabled"),
                    TpmPresent = true,
                    TpmReady = true,
                    TpmText = "Active (v2.0)",
                    BitLockerProtected = false,
                    BitLockerText = loc.Get("common.disabled"),
                    AntivirusActive = true,
                    AntivirusText = "Windows Defender",
                    LicenseStatusCode = 1,
                    LicenseText = "Licensed"
                }
            };

            data.StandardFields =
            [
                new(loc.Get("field.deviceType"), data.DeviceType),
                new(loc.Get("field.computerName"), data.ComputerName),
                new(loc.Get("field.activeUser"), "=SUM(1,2)"),
                new(loc.Get("field.manufacturerModel"), data.ManufacturerModel),
                new(loc.Get("field.serialNumber"), data.SerialNumber)
            ];
            data.FieldGroups = [new(loc.Get("group.device"), data.StandardFields.Select(f => f.Key).ToList())];
            return Task.FromResult(data);
        }
    }

    private sealed class MockPeripheralCollector : IPeripheralCollector
    {
        public Task<PeripheralInventoryData> CollectAsync(ReportOptions options, ILocalizer loc, IList<CollectionWarning> warnings, CancellationToken ct)
        {
            return Task.FromResult(new PeripheralInventoryData
            {
                Monitors =
                [
                    new MonitorDetail { Manufacturer = "Dell", Model = "U2723QE", SerialNumber = "CN0XYZ", IsInternal = false, ScreenSizeInches = "27\"", Resolution = "3840 x 2160", RefreshRateHz = "60 Hz", ConnectionType = "DisplayPort" }
                ],
                Keyboards =
                [
                    new PeripheralDevice { Category = "Keyboard", Manufacturer = "Logitech", Model = "MX Keys", SerialNumber = loc.Get("common.serialNotProvided"), ConnectionType = "Bluetooth", IsConnected = true, Status = loc.Get("common.connected") }
                ]
            });
        }
    }

    private sealed class MockTelemetryCollector : IHealthTelemetryCollector
    {
        public Task<HealthTelemetryData> CollectAsync(CoreInventoryData core, ReportOptions options, ILocalizer loc, IList<CollectionWarning> warnings, CancellationToken ct)
        {
            return Task.FromResult(new HealthTelemetryData
            {
                CpuTemperatureC = 55,
                DiskHealth = [new DiskHealthTelemetry { Model = "Samsung PM9A1", HealthStatus = "Healthy", SmartFailurePredicted = false, WearPercent = 5 }],
                DefenderRealTimeEnabled = true,
                DefenderStatusText = loc.Get("common.enabled"),
                FirewallDomainEnabled = true,
                FirewallPrivateEnabled = true,
                FirewallPublicEnabled = true,
                FirewallSummaryText = "All Enabled",
                UacEnabled = true,
                GatewayPingSuccess = true,
                GatewayPingMs = 2,
                TestedGateway = "10.10.1.1",
                DnsTcp53Success = true,
                TestedDnsServer = "10.10.1.2"
            });
        }
    }

    [Theory]
    [InlineData("tr-TR", ReportMode.Standard)]
    [InlineData("tr-TR", ReportMode.Advanced)]
    [InlineData("en-US", ReportMode.Standard)]
    [InlineData("en-US", ReportMode.Advanced)]
    public async Task OrchestratorGeneratesValidHtmlDocxAndCsv(string lang, ReportMode mode)
    {
        string outDir = Path.Combine(Path.GetTempPath(), "ITR_Out_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outDir);

        try
        {
            var loc = new JsonLocalizer(lang);
            var orchestrator = new ReportOrchestrator(
                new MockCoreCollector(),
                new MockPeripheralCollector(),
                new MockTelemetryCollector(),
                new HealthEvaluator(),
                new HtmlReportGenerator(),
                new DocxReportGenerator(),
                new CsvReportGenerator());

            var options = new ReportOptions
            {
                LanguageCode = lang,
                Mode = mode,
                OutputDirectory = outDir,
                IsAdministrator = true,
                ComputerName = "CORP-NB-01"
            };

            FullDeviceReport report = await orchestrator.RunAsync(options, loc);

            Assert.True(File.Exists(report.Files.HtmlPath));
            Assert.True(File.Exists(report.Files.DocxPath));
            Assert.True(File.Exists(report.Files.CsvPath));

            // 1. Validate HTML: offline, XSS-safe, sticky nav & expected sections
            string html = await File.ReadAllTextAsync(report.Files.HtmlPath);
            Assert.DoesNotContain("http://", html);
            Assert.DoesNotContain("https://", html);
            Assert.DoesNotContain("<script>test</script>", html);
            Assert.Contains("&lt;script&gt;test&lt;/script&gt;", html);
            Assert.Contains("id=\"overview\"", html);
            Assert.Contains("id=\"device\"", html);
            Assert.Contains("id=\"os\"", html);
            Assert.Contains("id=\"hardware\"", html);
            Assert.Contains("id=\"security\"", html);
            Assert.Contains("id=\"network\"", html);
            if (mode == ReportMode.Advanced)
            {
                Assert.Contains("id=\"peripherals\"", html);
                Assert.Contains("id=\"health\"", html);
                Assert.Contains("id=\"findings\"", html);
                Assert.Contains("id=\"recommendations\"", html);
            }

            // 2. Validate DOCX ZIP & XML well-formedness
            using (ZipArchive zip = ZipFile.OpenRead(report.Files.DocxPath))
            {
                ZipArchiveEntry? docEntry = zip.GetEntry("word/document.xml");
                Assert.NotNull(docEntry);
                using var sr = new StreamReader(docEntry!.Open());
                string xml = await sr.ReadToEndAsync();
                XDocument parsed = XDocument.Parse(xml);
                Assert.NotNull(parsed.Root);
            }

            // 3. Validate CSV UTF-8 BOM, locale delimiter & formula neutralization
            byte[] csvBytes = await File.ReadAllBytesAsync(report.Files.CsvPath);
            Assert.True(csvBytes.Length > 3 && csvBytes[0] == 0xEF && csvBytes[1] == 0xBB && csvBytes[2] == 0xBF);
            string csvText = await File.ReadAllTextAsync(report.Files.CsvPath);
            Assert.Contains("'=SUM(1,2)", csvText);
            string expectedSep = lang == "tr-TR" ? ";" : ",";
            Assert.Contains(expectedSep, csvText);
        }
        finally
        {
            Directory.Delete(outDir, true);
        }
    }
}
