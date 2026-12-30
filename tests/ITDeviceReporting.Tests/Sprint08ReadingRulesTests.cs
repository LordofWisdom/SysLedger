using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>What the report says about BitLocker and disks for every answer Windows can give (SL-009).</summary>
public sealed class Sprint08ReadingRulesTests
{
    [Theory]
    [InlineData(1, 1, true, "common.bitlockerOn")]
    [InlineData(1, null, true, "common.bitlockerOn")]
    [InlineData(0, 0, false, "common.bitlockerOff")]
    [InlineData(0, 1, false, "common.bitlockerSuspended")]
    [InlineData(0, 2, false, "common.bitlockerEncrypting")]
    [InlineData(0, 3, false, "common.bitlockerDecrypting")]
    [InlineData(0, 4, false, "common.bitlockerSuspended")]
    [InlineData(0, 5, false, "common.bitlockerSuspended")]
    public void BitLockerAnswerOfWmiIsTranslated(int? protection, int? conversion, bool isProtected, string key) =>
        Assert.Equal(new BitLockerReading(isProtected, key, DataReliability.Verified), BitLockerRules.FromWmi(protection, conversion));

    [Theory]
    [InlineData(null, null)]
    [InlineData(null, 0)]
    [InlineData(0, null)]
    [InlineData(2, 1)]
    [InlineData(2, null)]
    [InlineData(9, 0)]
    [InlineData(0, 9)]
    public void MissingBitLockerAnswerIsNotReportedAsUnencrypted(int? protection, int? conversion) =>
        Assert.Null(BitLockerRules.FromWmi(protection, conversion));

    [Theory]
    [InlineData(1, true, "common.bitlockerOn")]
    [InlineData(2, false, "common.bitlockerOff")]
    [InlineData(3, false, "common.bitlockerEncrypting")]
    [InlineData(4, false, "common.bitlockerDecrypting")]
    [InlineData(5, false, "common.bitlockerSuspended")]
    [InlineData(6, true, "common.bitlockerLocked")]
    [InlineData(8, false, "common.bitlockerWaiting")]
    public void BitLockerAnswerOfExplorerIsTranslated(int value, bool isProtected, string key) =>
        Assert.Equal(new BitLockerReading(isProtected, key, DataReliability.Supported), BitLockerRules.FromShell(value));

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(99)]
    public void UnknownBitLockerAnswerOfExplorerIsNoStatement(int? value) => Assert.Null(BitLockerRules.FromShell(value));

    [Theory]
    [InlineData(0, "Healthy")]
    [InlineData(1, "Warning")]
    [InlineData(2, "Unhealthy")]
    [InlineData(5, "Unknown")]
    [InlineData(null, "Unknown")]
    public void StorageHealthCodeIsTranslated(int? code, string expected) => Assert.Equal(expected, DiskHealthRules.FromStorageCode(code));

    [Theory]
    [InlineData("OK", "Healthy")]
    [InlineData("Pred Fail", "Unhealthy")]
    [InlineData("Error", "Unhealthy")]
    [InlineData("NonRecover", "Unhealthy")]
    [InlineData("Degraded", "Warning")]
    [InlineData("Stressed", "Warning")]
    [InlineData("No Contact", "Unknown")]
    [InlineData("", "Unknown")]
    [InlineData(null, "Unknown")]
    public void Win32DiskStatusIsTranslated(string? status, string expected) => Assert.Equal(expected, DiskHealthRules.FromWin32Status(status));

    [Fact]
    public void PredictedFailureWinsOverEverythingElse() =>
        Assert.Equal("common.smartFailed", DiskHealthRules.SmartTextKey(new DiskCounters(FailurePredicted: true, WearPercent: 1), "Healthy", true));

    [Theory]
    [InlineData(true, "common.smartUnavailable")]
    [InlineData(false, "common.smartAdminRequired")]
    public void DiskWithoutAnyValueIsNeverNormal(bool isAdministrator, string expected) =>
        Assert.Equal(expected, DiskHealthRules.SmartTextKey(new DiskCounters(), "Healthy", isAdministrator));

    [Fact]
    public void TemperatureOrHoursAloneDoNotMakeADiskNormal()
    {
        var counters = new DiskCounters(TemperatureC: 35, PowerOnHours: 1200);
        Assert.Equal("common.smartUnavailable", DiskHealthRules.SmartTextKey(counters, "Unknown", true));
        Assert.Equal("common.smartHealthy", DiskHealthRules.SmartTextKey(counters, "Healthy", true));
    }

    [Theory]
    [InlineData(69, 89, 0L, 0L, "Healthy", "common.smartHealthy")]
    [InlineData(70, 0, 0L, 0L, "Healthy", "common.warning")]
    [InlineData(40, 90, 0L, 0L, "Healthy", "common.warning")]
    [InlineData(40, 0, 1L, 0L, "Healthy", "common.warning")]
    [InlineData(40, 0, 0L, 1L, "Healthy", "common.warning")]
    [InlineData(40, 0, 0L, 0L, "Warning", "common.warning")]
    [InlineData(40, 0, 0L, 0L, "Unhealthy", "common.warning")]
    public void WarningStartsAtTheDocumentedLimits(int temperature, int wear, long read, long write, string health, string expected) =>
        Assert.Equal(expected, DiskHealthRules.SmartTextKey(new DiskCounters(false, temperature, wear, read + write, 0, 10, read + write), health, true));

    /// <summary>Windows counts errors that the drive repaired itself in the total; healthy drives have them as well.</summary>
    [Fact]
    public void ErrorsTheDriveRepairedItselfAreNoWarning() =>
        Assert.Equal("common.smartHealthy", DiskHealthRules.SmartTextKey(new DiskCounters(null, 40, 3, 5000, 20, 10, 0), "Healthy", true));

    [Fact]
    public void CountersOfADiskAreAskedByItsEscapedName() =>
        Assert.Equal(
            @"ASSOCIATORS OF {MSFT_PhysicalDisk.ObjectId=""{1}\\\\CORP-LT-07\\root/Demo\\Disk.ObjectId=\""{0}:PD:{1}\""""} WHERE ResultClass = MSFT_StorageReliabilityCounter",
            DiskHealthRules.CounterQuery(@"{1}\\CORP-LT-07\root/Demo\Disk.ObjectId=""{0}:PD:{1}"""));

    [Fact]
    public void ImpossibleCountersAreDropped()
    {
        DiskCounters cleaned = new DiskCounters(null, 0, 255, -1, -1, -1, -1).WithoutImpossibleValues();
        Assert.False(cleaned.AnyRead);
        var possible = new DiskCounters(false, 119, 100, 0, 0, 0);
        Assert.Equal(possible, possible.WithoutImpossibleValues());
    }

    [Theory]
    [InlineData("SCSI\\DISK&VEN_DEMO\\5&1&0&1", "SCSI\\Disk&Ven_Demo\\5&1&0&1_0", true)]
    [InlineData("SCSI\\DISK&VEN_DEMO\\5&1&0&1", "SCSI\\Disk&Ven_Demo\\5&1&0&1", true)]
    [InlineData("SCSI\\DISK&VEN_DEMO\\5&1&0&1", "SCSI\\Disk&Ven_Demo\\5&1&0&10_0", false)]
    [InlineData("SCSI\\DISK&VEN_DEMO\\5&1&0&1", "SCSI\\Disk&Ven_Demo\\5&1&0&1_", false)]
    [InlineData("", "SCSI\\Disk&Ven_Demo\\5&1&0&1_0", false)]
    [InlineData(null, null, false)]
    public void SmartRowIsMatchedToTheRightDisk(string? device, string? instance, bool expected) =>
        Assert.Equal(expected, DiskHealthRules.IsSmartRowOf(device, instance));

    [Fact]
    public void NoToTheAdministratorQuestionIsNotAFailure()
    {
        Assert.Equal(ElevationResult.Declined, ElevationResults.FromError(new System.ComponentModel.Win32Exception(1223)));
        Assert.Equal(ElevationResult.Failed, ElevationResults.FromError(new System.ComponentModel.Win32Exception(5)));
        Assert.Equal(ElevationResult.Failed, ElevationResults.FromError(new InvalidOperationException()));
    }

    [Theory]
    [InlineData("en-US", "Critical · SMART Failure Predicted")]
    [InlineData("tr-TR", "Kritik · SMART Arıza Uyarısı")]
    public void FindingOfAFailingDiskIsWrittenInTheLanguageOfTheReport(string language, string expected)
    {
        var loc = new JsonLocalizer(language);
        var telemetry = new HealthTelemetryData();
        telemetry.DiskHealth.Add(new DiskHealthTelemetry
        {
            Model = "Example SSD 1000", HealthStatus = "Unhealthy", SmartFailurePredicted = true, SmartStatusText = loc.Get("common.smartFailed")
        });

        HealthAnalysisResult result = new HealthEvaluator().Evaluate(new CoreInventoryData(), telemetry, true, loc);

        Assert.Equal(expected, Assert.Single(result.Findings, f => f.Id == "DSK-01").CurrentValue);
    }

    [Theory]
    [InlineData("Healthy", null, null, 100, "")]
    [InlineData("Unknown", null, null, 100, "")]
    [InlineData("Warning", null, null, 75, "DSK-06")]
    [InlineData("Warning", false, 84, 75, "DSK-06")]
    [InlineData("Warning", null, 85, 75, "DSK-04")]
    [InlineData("Warning", true, null, 40, "DSK-01")]
    [InlineData("Unhealthy", null, null, 40, "DSK-01")]
    public void DriveStateLowersTheStorageScoreOnce(string health, bool? predicted, int? wear, int score, string finding)
    {
        var telemetry = new HealthTelemetryData();
        telemetry.DiskHealth.Add(new DiskHealthTelemetry { Model = "Example SSD 500", HealthStatus = health, SmartFailurePredicted = predicted, WearPercent = wear });

        HealthAnalysisResult result = new HealthEvaluator().Evaluate(new CoreInventoryData(), telemetry, true, new JsonLocalizer("en-US"));

        Assert.Equal(score, Assert.Single(result.Categories, c => c.Key == "storage").Score);
        Assert.Equal(finding, string.Join(",", result.Findings.Where(f => f.Id.StartsWith("DSK-", StringComparison.Ordinal)).Select(f => f.Id)));
    }

    [Theory]
    [InlineData("en-US", "Warning")]
    [InlineData("tr-TR", "Uyarı")]
    public void DriveWarningIsAMediumFinding(string language, string value)
    {
        var loc = new JsonLocalizer(language);
        var telemetry = new HealthTelemetryData();
        telemetry.DiskHealth.Add(new DiskHealthTelemetry { Model = "Example SSD 500", HealthStatus = "Warning" });

        HealthFinding finding = Assert.Single(new HealthEvaluator().Evaluate(new CoreInventoryData(), telemetry, true, loc).Findings, f => f.Id == "DSK-06");

        Assert.Equal(FindingSeverity.Medium, finding.Severity);
        Assert.Equal(value, finding.CurrentValue);
        Assert.Contains("Example SSD 500", finding.Component, StringComparison.Ordinal);
        Assert.DoesNotContain("issue.disk", finding.Title + finding.CauseAndRisk + finding.Recommendation + finding.AdvancedInvestigation, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en-US", "Encrypted")]
    [InlineData("tr-TR", "Şifrelenmemiş")]
    public void SuspendedBitLockerIsNotCalledUnencrypted(string language, string wrong)
    {
        var loc = new JsonLocalizer(language);
        var core = new CoreInventoryData();
        core.Security.BitLockerProtected = false;
        core.Security.BitLockerText = loc.Get("common.bitlockerSuspended");

        HealthAnalysisResult result = new HealthEvaluator().Evaluate(core, new HealthTelemetryData(), true, loc);

        HealthFinding finding = Assert.Single(result.Findings, f => f.Id == "SEC-03");
        Assert.DoesNotContain(wrong, finding.Title, StringComparison.Ordinal);
        Assert.DoesNotContain(result.ImpactFactors, f => f.Contains(loc.Get("common.bitlockerOff"), StringComparison.Ordinal));
    }
}
