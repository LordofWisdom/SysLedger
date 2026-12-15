using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using Xunit;

namespace ITDeviceReporting.Tests;

public sealed class HealthEvaluatorTests
{
    private static CoreInventoryData CreateHealthyLaptop() => new()
    {
        ComputerName = "LAPTOP-01",
        CpuCurrentLoadPercent = 22,
        TotalRamGb = 16,
        FreeRamGb = 8,
        Uptime = TimeSpan.FromDays(2),
        LogicalDisks = [new LogicalDiskInfo { DriveLetter = "C:", TotalGb = 500, FreeGb = 250 }],
        PhysicalDisks = [new PhysicalDiskInfo { Model = "NVMe SSD", HealthStatus = "Healthy" }],
        Battery = new BatteryInfo { DesignCapacityMwh = 60000, FullChargeCapacityMwh = 55000, CycleCount = 85 },
        NetworkAdapters = [new NetworkAdapterInfo { Description = "Wi-Fi 6", IpAddresses = "10.0.0.10", IsUp = true }],
        Security = new SecuritySummary
        {
            SecureBootEnabled = true,
            TpmPresent = true,
            TpmReady = true,
            BitLockerProtected = true,
            AntivirusActive = true,
            LicenseStatusCode = 1,
            LicenseText = "Licensed"
        }
    };

    private static HealthTelemetryData CreateHealthyTelemetry() => new()
    {
        CpuTemperatureC = 52,
        DiskHealth = [new DiskHealthTelemetry { Model = "NVMe SSD", HealthStatus = "Healthy", SmartFailurePredicted = false, WearPercent = 8 }],
        PendingReboot = false,
        KernelPowerOrBugCheckCount = 0,
        DiskErrorEventCount = 0,
        WheaErrorEventCount = 0,
        DefenderRealTimeEnabled = true,
        FirewallDomainEnabled = true,
        FirewallPrivateEnabled = true,
        FirewallPublicEnabled = true,
        UacEnabled = true,
        GatewayPingSuccess = true,
        DnsTcp53Success = true
    };

    [Fact]
    public void HealthyLaptopScoresExcellent()
    {
        var evaluator = new HealthEvaluator();
        var loc = new JsonLocalizer("tr-TR");
        HealthAnalysisResult result = evaluator.Evaluate(CreateHealthyLaptop(), CreateHealthyTelemetry(), true, loc);

        Assert.Equal(100, result.OverallScore);
        Assert.Equal("excellent", result.ScoreBandKey);
        Assert.Empty(result.Findings);
    }

    [Fact]
    public void DesktopWithoutBatteryIsNotPenalized()
    {
        CoreInventoryData desktop = CreateHealthyLaptop();
        desktop.Battery = null;
        var evaluator = new HealthEvaluator();
        HealthAnalysisResult result = evaluator.Evaluate(desktop, CreateHealthyTelemetry(), true, new JsonLocalizer("en-US"));

        Assert.Equal(100, result.OverallScore);
        CategoryScore bat = Assert.Single(result.Categories, c => c.Key == "battery");
        Assert.False(bat.IsMeasured);
    }

    [Fact]
    public void SingleCriticalFindingCapsScoreAt59()
    {
        CoreInventoryData core = CreateHealthyLaptop();
        HealthTelemetryData tel = CreateHealthyTelemetry();
        tel.DiskHealth[0].SmartFailurePredicted = true;

        var evaluator = new HealthEvaluator();
        HealthAnalysisResult result = evaluator.Evaluate(core, tel, true, new JsonLocalizer("tr-TR"));

        Assert.Equal(1, result.CriticalCount);
        Assert.True(result.OverallScore <= 59);
    }

    [Fact]
    public void TwoCriticalFindingsCapScoreAt39()
    {
        CoreInventoryData core = CreateHealthyLaptop();
        core.Security.AntivirusActive = false;
        HealthTelemetryData tel = CreateHealthyTelemetry();
        tel.DiskHealth[0].SmartFailurePredicted = true;
        tel.DefenderRealTimeEnabled = false;

        var evaluator = new HealthEvaluator();
        HealthAnalysisResult result = evaluator.Evaluate(core, tel, true, new JsonLocalizer("en-US"));

        Assert.True(result.CriticalCount >= 2);
        Assert.True(result.OverallScore <= 39);
    }

    [Fact]
    public void EmptyAndStandardUserInputsDoNotThrow()
    {
        var evaluator = new HealthEvaluator();
        HealthAnalysisResult result = evaluator.Evaluate(new CoreInventoryData(), new HealthTelemetryData(), false, new JsonLocalizer("tr-TR"));

        Assert.InRange(result.OverallScore, 0, 100);
        Assert.Contains(result.Findings, f => f.Id == "PRIV-01");
    }
}
