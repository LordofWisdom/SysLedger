using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>
/// Findings must state exactly what was measured: crash breakdown, the services behind
/// service terminations, Legacy BIOS vs. disabled Secure Boot and the TPM caveat for BitLocker.
/// All data is synthetic.
/// </summary>
public sealed class FindingAccuracyTests
{
    private static CoreInventoryData Core() => new()
    {
        ComputerName = "SYNTH-01",
        CpuCurrentLoadPercent = 10,
        TotalRamGb = 16,
        FreeRamGb = 8,
        Uptime = TimeSpan.FromDays(1),
        LogicalDisks = [new LogicalDiskInfo { DriveLetter = "C:", TotalGb = 500, FreeGb = 250 }],
        Security = new SecuritySummary
        {
            SecureBootEnabled = true,
            TpmPresent = true,
            TpmReady = true,
            BitLockerProtected = true,
            AntivirusActive = true,
            LicenseStatusCode = 1,
            FirmwareType = "UEFI"
        }
    };

    private static HealthTelemetryData Tel() => new()
    {
        KernelPowerOrBugCheckCount = 0,
        BsodEventCount = 0,
        ServiceCrashEventCount = 0,
        PendingReboot = false,
        UacEnabled = true
    };

    private static HealthFinding Find(HealthAnalysisResult r, string id) => Assert.Single(r.Findings, f => f.Id == id);

    [Fact]
    public void CrashFindingShowsBugCheckAndUnexpectedShutdownBreakdown()
    {
        HealthTelemetryData tel = Tel();
        tel.KernelPowerOrBugCheckCount = 3;
        tel.BsodEventCount = 1;
        HealthFinding f = Find(new HealthEvaluator().Evaluate(Core(), tel, true, new JsonLocalizer("en-US")), "OS-03");

        Assert.Equal("3 event(s) (BugCheck/BSOD: 1, unexpected shutdown: 2)", f.CurrentValue);
        Assert.Contains("30 days", f.CauseAndRisk);
        Assert.DoesNotContain("14", f.CauseAndRisk);
    }

    [Fact]
    public void ServiceTerminationFindingNamesTopServicesAndOnly7031And7034()
    {
        HealthTelemetryData tel = Tel();
        tel.ServiceCrashEventCount = 5;
        tel.ServiceCrashTopServices = ["Example Agent (x4)", "Sample Updater (x1)"];
        HealthFinding f = Find(new HealthEvaluator().Evaluate(Core(), tel, true, new JsonLocalizer("tr-TR")), "OS-08");

        Assert.Equal("5 — Example Agent (x4), Sample Updater (x1)", f.CurrentValue);
        Assert.Contains("7031", f.AdvancedInvestigation);
        Assert.DoesNotContain("7023", f.AdvancedInvestigation);
    }

    [Fact]
    public void LegacyBiosProducesLegacyBootFindingInsteadOfGenericSecureBoot()
    {
        CoreInventoryData core = Core();
        core.Security.SecureBootEnabled = false;
        core.Security.FirmwareType = "Legacy BIOS";
        HealthFinding f = Find(new HealthEvaluator().Evaluate(core, Tel(), true, new JsonLocalizer("en-US")), "SEC-01");

        Assert.Contains("Legacy BIOS", f.Title);
        Assert.Contains("MBR2GPT", f.Recommendation);
    }

    [Fact]
    public void UefiSecureBootOffRecommendsEnablingWithoutGptGuess()
    {
        CoreInventoryData core = Core();
        core.Security.SecureBootEnabled = false;
        HealthFinding f = Find(new HealthEvaluator().Evaluate(core, Tel(), true, new JsonLocalizer("en-US")), "SEC-01");

        Assert.Equal("Secure Boot Disabled", f.Title);
        Assert.DoesNotContain("GPT", f.Recommendation);
        Assert.Contains("BitLocker", f.Recommendation);
    }

    [Theory]
    [InlineData(true, true, false)]
    [InlineData(false, null, true)]
    [InlineData(true, false, true)]
    public void BitLockerRecommendationAddsTpmCaveatOnlyWithoutUsableTpm(bool tpmPresent, bool? tpmReady, bool expectCaveat)
    {
        CoreInventoryData core = Core();
        core.Security.BitLockerProtected = false;
        core.Security.TpmPresent = tpmPresent;
        core.Security.TpmReady = tpmReady;
        HealthFinding f = Find(new HealthEvaluator().Evaluate(core, Tel(), true, new JsonLocalizer("en-US")), "SEC-03");

        Assert.Equal(expectCaveat, f.Recommendation.Contains("no usable TPM", StringComparison.Ordinal));
    }
}
