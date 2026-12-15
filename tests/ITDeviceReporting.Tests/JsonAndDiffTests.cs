using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using ITDeviceReporting.Security;
using Xunit;

namespace ITDeviceReporting.Tests;

public sealed class JsonAndDiffTests
{
    private static FullDeviceReport BuildBaselineReport(DateTimeOffset generatedAt, int score, double ramGb, double freeC, bool bitLocker, List<InstalledSoftwareInfo>? software = null)
    {
        return new FullDeviceReport
        {
            Mode = ReportMode.Advanced,
            LanguageCode = "tr-TR",
            GeneratedAt = generatedAt,
            ComputerName = "CORP-LT-07",
            IsAdministrator = true,
            Handover = new CorporateHandoverMetadata
            {
                OrganizationName = "Contoso IT",
                Department = "Engineering",
                AssetTag = "IT-2026-0042",
                AssignedTo = "Mustafa Gültekin"
            },
            Core = new CoreInventoryData
            {
                ComputerName = "CORP-LT-07",
                OsSummary = "Microsoft Windows 11 Enterprise 64-bit | 25H2",
                BiosVersion = "1.30",
                BiosReleaseDate = "2026-01-10",
                CpuName = "Intel Core Ultra 7 165U",
                InstalledRamGb = ramGb,
                TotalRamGb = ramGb,
                RamModulesSummary = $"{ramGb:0.#} GB LPDDR5X",
                LogicalDisks = [new LogicalDiskInfo { DriveLetter = "C:", TotalGb = 950, FreeGb = freeC }],
                Battery = new BatteryInfo { DesignCapacityMwh = 60000, FullChargeCapacityMwh = 57000 },
                Security = new SecuritySummary
                {
                    SecureBootEnabled = true,
                    SecureBootText = "Etkin",
                    BitLockerProtected = bitLocker,
                    BitLockerText = bitLocker ? "Etkin (Şifreli)" : "Devre Dışı (Şifresiz)",
                    AntivirusActive = true,
                    AntivirusText = "Windows Defender (Aktif)",
                    TpmText = "TPM 2.0 (Aktif)"
                },
                InstalledSoftware = software ?? []
            },
            Health = new HealthAnalysisResult
            {
                OverallScore = score,
                ScoreBandLabel = score >= 90 ? "Çok İyi" : "İyi",
                DataCoveragePercent = 92,
                MeasuredProbesCount = 12,
                TotalProbesCount = 13,
                Findings = bitLocker
                    ? []
                    : [new HealthFinding { Id = "SEC-03", Title = "BitLocker Kapalı", CurrentValue = "Devre Dışı", Severity = FindingSeverity.High }]
            },
            Files = new ReportOutputFiles { BaseFileName = $"CORP-LT-07_{generatedAt:yyyyMMdd}" }
        };
    }

    [Fact]
    public void JsonGeneratorAndDiffServiceDetectHardwareSecurityHealthAndSoftwareChanges()
    {
        var loc = new JsonLocalizer("tr-TR");
        string tempDir = Path.Combine(Path.GetTempPath(), "ITR_JsonDiff_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            var older = BuildBaselineReport(
                new DateTimeOffset(2026, 10, 1, 10, 0, 0, TimeSpan.FromHours(3)),
                score: 82,
                ramGb: 16,
                freeC: 400,
                bitLocker: false,
                software:
                [
                    new InstalledSoftwareInfo { Name = "7-Zip", Version = "24.08", Publisher = "Igor Pavlov" },
                    new InstalledSoftwareInfo { Name = "Legacy VPN", Version = "1.0", Publisher = "OldCorp" }
                ]);

            var newer = BuildBaselineReport(
                new DateTimeOffset(2026, 12, 14, 14, 0, 0, TimeSpan.FromHours(3)),
                score: 96,
                ramGb: 32,
                freeC: 350,
                bitLocker: true,
                software:
                [
                    new InstalledSoftwareInfo { Name = "7-Zip", Version = "24.09", Publisher = "Igor Pavlov" },
                    new InstalledSoftwareInfo { Name = "Visual Studio Code", Version = "1.98", Publisher = "Microsoft" }
                ]);

            string olderJson = Path.Combine(tempDir, "older.json");
            string newerJson = Path.Combine(tempDir, "newer.json");

            var jsonGen = new JsonReportGenerator();
            jsonGen.Generate(older, loc, olderJson);
            jsonGen.Generate(newer, loc, newerJson);

            Assert.True(File.Exists(olderJson));
            Assert.Contains("\"schemaVersion\": 1", File.ReadAllText(olderJson));
            Assert.Contains("IT-2026-0042", File.ReadAllText(olderJson));

            // Even when passed in reverse order, CompareFiles normalizes chronologically
            ReportDiffResult diff = new ReportDiffService().CompareFiles(newerJson, olderJson, loc);

            Assert.Equal(14, diff.HealthScoreDelta);
            Assert.Equal(16, diff.RamGbDelta);
            Assert.Equal(-50, diff.SystemDriveFreeGbDelta);
            Assert.True(diff.ImprovedCount >= 3); // RAM upgrade + BitLocker enabled + Health score + SEC-03 resolved
            Assert.Contains(diff.Items, i => i.Field == "Visual Studio Code" && i.Kind == DiffChangeKind.Added);
            Assert.Contains(diff.Items, i => i.Field == "Legacy VPN" && i.Kind == DiffChangeKind.Removed);
            Assert.Contains(diff.Items, i => i.Field == "7-Zip" && i.Kind == DiffChangeKind.Changed);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void HandoverMetadataRendersWhenPresentAndOmittedWhenEmpty()
    {
        var loc = new JsonLocalizer("tr-TR");
        var reportWithHandover = BuildBaselineReport(DateTimeOffset.Now, 95, 32, 400, true);
        reportWithHandover.Mode = ReportMode.OnePageSummary;

        var htmlGen = new HtmlReportGenerator();
        string withHtml = htmlGen.BuildOnePageSummaryHtml(reportWithHandover, loc);
        Assert.Contains("IT-2026-0042", withHtml);
        Assert.Contains("Contoso IT", withHtml);

        reportWithHandover.Handover = null;
        string withoutHtml = htmlGen.BuildOnePageSummaryHtml(reportWithHandover, loc);
        Assert.DoesNotContain("IT-2026-0042", withoutHtml);
    }

    [Fact]
    public void HealthEvaluatorPopulatesIndependentDataCoverageMetrics()
    {
        var loc = new JsonLocalizer("tr-TR");
        var core = new CoreInventoryData
        {
            ComputerName = "COV-TEST",
            CpuCurrentLoadPercent = 15,
            TotalRamGb = 32,
            FreeRamGb = 20,
            LogicalDisks = [new LogicalDiskInfo { DriveLetter = "C:", TotalGb = 500, FreeGb = 300 }],
            NetworkAdapters = [new NetworkAdapterInfo { Description = "Ethernet", IsUp = true }],
            Security = new SecuritySummary { SecureBootEnabled = true, BitLockerProtected = true, AntivirusActive = true, LicenseStatusCode = 1 }
        };
        var tel = new HealthTelemetryData
        {
            CriticalServices = [new ServiceStateInfo { ServiceName = "mpssvc", IsCritical = true, IsRunning = true, StartMode = "Automatic" }]
        };

        HealthAnalysisResult res = new HealthEvaluator().Evaluate(core, tel, isAdministrator: false, loc);
        Assert.InRange(res.DataCoveragePercent, 1, 100);
        Assert.True(res.TotalProbesCount >= 10);
        Assert.True(res.MeasuredProbesCount < res.TotalProbesCount);
        Assert.Contains("%", res.DataCoverageSummary);
    }

    [Fact]
    public void CommandLineGuardParsesSilentSoftwareDocxAndChooseLangFlags()
    {
        LaunchArguments parsed = CommandLineGuard.Parse(["--lang", "en-US", "--mode", "Advanced", "--silent", "--software", "--no-docx", "--choose-lang"]);
        Assert.Equal("en-US", parsed.LanguageCode);
        Assert.Equal("Advanced", parsed.Mode);
        Assert.True(parsed.Silent);
        Assert.True(parsed.AutoRun);
        Assert.True(parsed.IncludeInstalledSoftware);
        Assert.Equal(false, parsed.IncludeDocx);
        Assert.True(parsed.ChooseLanguage);
    }
}
