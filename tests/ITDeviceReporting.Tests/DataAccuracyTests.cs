using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using Xunit;

namespace ITDeviceReporting.Tests;

public sealed class DataAccuracyTests
{
    [Theory]
    [InlineData("To Be Filled By O.E.M.")]
    [InlineData("Default string")]
    [InlineData("System Product Name")]
    [InlineData("Not Specified")]
    [InlineData("00000000")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF")]
    [InlineData("   ")]
    [InlineData(null)]
    public void OemPlaceholdersAreRejected(string? raw)
    {
        Assert.True(HardwareValueValidator.IsOemPlaceholder(raw));
        Assert.Equal(string.Empty, HardwareValueValidator.CleanOrEmpty(raw));
    }

    [Theory]
    [InlineData("SN908172635", "SN908172635")]
    [InlineData("  LATITUDE   7440  ", "LATITUDE 7440")]
    [InlineData("11223344-5566-7788-99AA-BBCCDDEEFF00", "11223344-5566-7788-99AA-BBCCDDEEFF00")]
    public void GenuineHardwareValuesPassValidation(string raw, string expected)
    {
        Assert.False(HardwareValueValidator.IsOemPlaceholder(raw));
        Assert.Equal(expected, HardwareValueValidator.CleanOrEmpty(raw));
    }

    [Theory]
    [InlineData("HID Keyboard Device")]
    [InlineData("HID-compliant mouse")]
    [InlineData("Microsoft AC Adapter")]
    [InlineData("Generic PnP Monitor")]
    [InlineData("USB Input Device")]
    [InlineData("(Standard keyboards)")]
    public void GenericDriverNamesAreDetected(string name)
    {
        Assert.True(HardwareValueValidator.IsGenericDriverName(name));
    }

    [Theory]
    [InlineData("Demo Ergonomic Mouse")]
    [InlineData("Demo 24-inch Display")]
    [InlineData("DEMO-NVME-1TB SSD")]
    public void RealHardwareNamesAreNotMarkedGeneric(string name)
    {
        Assert.False(HardwareValueValidator.IsGenericDriverName(name));
    }

    [Theory]
    [InlineData("Microsoft")]
    [InlineData("(Standard keyboards)")]
    [InlineData("(Standard disk drives)")]
    [InlineData("(Standard monitor types)")]
    public void GenericDriverManufacturersAreRejected(string mfg)
    {
        Assert.True(HardwareValueValidator.IsGenericDriverManufacturer(mfg));
    }

    [Theory]
    [InlineData("802C", "Micron Technology")]
    [InlineData("0x80CE", "Samsung")]
    [InlineData("80AD", "SK Hynix")]
    [InlineData("0198", "Kingston")]
    [InlineData("029E", "Corsair")]
    [InlineData("Micron Technology", "Micron Technology")]
    [InlineData("BEEF", "")]
    [InlineData("0000", "")]
    public void RamManufacturerJedecDecodingAndHexFiltering(string raw, string expected)
    {
        Assert.Equal(expected, HardwareValueValidator.NormalizeRamManufacturer(raw));
    }

    [Theory]
    [InlineData("VMware, Inc.", "VMware Virtual Platform", "VMW71", "VMware")]
    [InlineData("innotek GmbH", "VirtualBox", "VBOX", "VirtualBox")]
    [InlineData("Microsoft Corporation", "Virtual Machine", "Hyper-V UEFI", "Hyper-V")]
    [InlineData("QEMU", "Standard PC", "SeaBIOS", "QEMU / KVM")]
    [InlineData("Dell Inc.", "Latitude 7440", "1.14.0", null)]
    public void VirtualizationDetectionDistinguishesVmFromPhysical(string mfg, string model, string bios, string? expected)
    {
        Assert.Equal(expected, HardwareValueValidator.DetectVirtualizationPlatform(mfg, model, bios));
    }

    [Fact]
    public void TriggerStartedStoppedWindowsUpdateServiceIsNotPenalized()
    {
        var core = new CoreInventoryData
        {
            ComputerName = "TEST-PC",
            CpuCurrentLoadPercent = 10,
            TotalRamGb = 32,
            FreeRamGb = 20,
            Uptime = TimeSpan.FromDays(1),
            LogicalDisks = [new LogicalDiskInfo { DriveLetter = "C:", TotalGb = 500, FreeGb = 300 }],
            NetworkAdapters = [new NetworkAdapterInfo { Description = "Ethernet", IpAddresses = "192.168.1.10", IsUp = true }],
            Security = new SecuritySummary
            {
                SecureBootEnabled = true,
                TpmPresent = true,
                TpmReady = true,
                BitLockerProtected = true,
                AntivirusActive = true,
                LicenseStatusCode = 1
            }
        };

        var tel = new HealthTelemetryData
        {
            CriticalServices =
            [
                new ServiceStateInfo { ServiceName = "wuauserv", Status = "Stopped", StartMode = "Manual", IsRunning = false, IsCritical = true, IsTriggerOrManual = true },
                new ServiceStateInfo { ServiceName = "mpssvc", Status = "Running", StartMode = "Automatic", IsRunning = true, IsCritical = true, IsTriggerOrManual = false }
            ],
            DefenderRealTimeEnabled = true,
            FirewallDomainEnabled = true,
            FirewallPrivateEnabled = true,
            FirewallPublicEnabled = true,
            UacEnabled = true,
            GatewayPingSuccess = true,
            DnsTcp53Success = true
        };

        var evaluator = new HealthEvaluator();
        HealthAnalysisResult result = evaluator.Evaluate(core, tel, isAdministrator: true, new JsonLocalizer("tr-TR"));

        Assert.Equal(100, result.OverallScore);
        Assert.DoesNotContain(result.Findings, f => f.Id == "OS-05");
    }

    [Fact]
    public void DisabledWindowsUpdateServiceIsFlagged()
    {
        var core = new CoreInventoryData { ComputerName = "TEST-PC", Security = new SecuritySummary { LicenseStatusCode = 1 } };
        var tel = new HealthTelemetryData
        {
            CriticalServices =
            [
                new ServiceStateInfo { ServiceName = "wuauserv", Status = "Stopped", StartMode = "Disabled", IsRunning = false, IsCritical = true, IsTriggerOrManual = true }
            ]
        };

        var evaluator = new HealthEvaluator();
        HealthAnalysisResult result = evaluator.Evaluate(core, tel, isAdministrator: true, new JsonLocalizer("tr-TR"));

        Assert.Contains(result.Findings, f => f.Id == "OS-05" && f.CurrentValue.Contains("wuauserv"));
    }

    [Fact]
    public void TurkishHtmlAndCsvContainLocalizedReliabilityAndSeverities()
    {
        var loc = new JsonLocalizer("tr-TR");
        var report = new FullDeviceReport
        {
            Mode = ReportMode.Advanced,
            LanguageCode = "tr-TR",
            ComputerName = "TEST-TR",
            Core = new CoreInventoryData
            {
                ComputerName = "TEST-TR",
                SystemUuid = "11223344-5566-7788-99AA-BBCCDDEEFF00",
                HardwareBuildType = loc.Get("common.oemSystem"),
                PhysicalDisks = [new PhysicalDiskInfo { Model = "KIOXIA NVMe", Manufacturer = "KIOXIA", MediaType = "SSD", BusType = "NVMe", SizeGb = 1000, HealthStatus = "Healthy" }],
                Security = new SecuritySummary
                {
                    SecureBootEnabled = false,
                    SecureBootText = loc.Get("common.disabled"),
                    SecureBootReliability = DataReliability.Verified,
                    BitLockerProtected = false,
                    BitLockerText = loc.Get("common.bitlockerOff"),
                    BitLockerReliability = DataReliability.Supported
                },
                StandardFields = [new(loc.Get("field.computerName"), "TEST-TR")],
                FieldGroups = [new(loc.Get("group.device"), [loc.Get("field.computerName")])]
            },
            Peripherals = new PeripheralInventoryData
            {
                Mice = [new PeripheralDevice { Category = loc.Get("periph.cat.mouse"), Manufacturer = "DemoVendor", Model = "Demo Ergonomic Mouse", SerialNumber = "DEMO-MOUSE-001", ConnectionType = "USB", IsConnected = true, Status = loc.Get("common.connected"), Reliability = DataReliability.Verified }]
            },
            Telemetry = new HealthTelemetryData
            {
                DiskHealth = [new DiskHealthTelemetry { Model = "KIOXIA NVMe", HealthStatus = "Healthy", SmartReliability = DataReliability.Unavailable, SmartStatusText = loc.Get("common.smartAdminRequired") }]
            }
        };

        report.Health = new HealthEvaluator().Evaluate(report.Core, report.Telemetry, false, loc);

        string html = new HtmlReportGenerator().BuildHtml(report, loc);
        string csv = new CsvReportGenerator().BuildCsv(report, loc);

        Assert.Contains("Doğrulandı", html);
        Assert.Contains("Desteklenen", html);
        Assert.Contains("Veri Güvenilirliği", html);
        Assert.Contains("Doğrulanamadı (Yönetici yetkisi gerekli)", html);
        Assert.DoesNotContain("Secure Boot: Disabled", html);
        Assert.DoesNotContain("BitLocker (C:): Disabled", html);
        Assert.Contains("Yüksek", csv);
        Assert.Contains("Orta", csv);
        Assert.DoesNotContain("\"High\"", csv);
        Assert.DoesNotContain("\"Medium\"", csv);
    }
}
