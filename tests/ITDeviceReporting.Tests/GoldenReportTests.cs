using System.Text.RegularExpressions;
using ITDeviceReporting.Core;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>
/// Compares whole reports with stored ones, so a change cannot alter a report without being seen in the diff.
/// English: the files in <c>examples/</c> (a healthy computer). Turkish: <c>Golden/</c> (the same computer with problems,
/// evaluated by the real rules). After an intended change run the tests once with <c>SYSLEDGER_WRITE_EXAMPLES=1</c>
/// and review the diff. All data is synthetic.
/// </summary>
public sealed class GoldenReportTests
{
    private const string SampleJson = "CORP-LT-07_Advanced-Health-Audit_EN.json";
    private static readonly bool Write = Environment.GetEnvironmentVariable("SYSLEDGER_WRITE_EXAMPLES") == "1";

    [Theory]
    [InlineData("CORP-LT-07_Advanced-Health-Audit_EN.html", ReportMode.Advanced)]
    [InlineData("CORP-LT-07_OnePage-Summary_EN.html", ReportMode.OnePageSummary)]
    [InlineData("CORP-LT-07_Advanced-Health-Audit_EN.csv", ReportMode.Advanced)]
    [InlineData(SampleJson, ReportMode.Advanced)]
    public void EnglishReportIsUnchanged(string file, ReportMode mode)
    {
        if (Write) return; // ExampleReportsTests writes these files.
        FullDeviceReport report = LoadSample(mode, "en-US");
        string expected = File.ReadAllText(Path.Combine(RepoRoot(), "examples", file));
        AssertSame(expected, Render(report, Path.GetExtension(file)), file);
    }

    [Theory]
    [InlineData("problems_TR.html")]
    [InlineData("problems_TR.csv")]
    public void TurkishReportOfAComputerWithProblemsIsUnchanged(string file)
    {
        string path = Path.Combine(RepoRoot(), "tests", "ITDeviceReporting.Tests", "Golden", file);
        string actual = Normalize(Render(CreateProblemReport(), Path.GetExtension(file)));
        if (Write)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, actual);
            return;
        }

        AssertSame(File.ReadAllText(path), actual, file);
    }

    private static FullDeviceReport CreateProblemReport()
    {
        var tr = new JsonLocalizer("tr-TR");
        FullDeviceReport report = LoadSample(ReportMode.Advanced, "tr-TR");
        report.Core.Security.BitLockerProtected = false;
        report.Core.Security.BitLockerText = tr.Get("common.bitlockerSuspended");
        report.Core.PhysicalDisks.Add(new PhysicalDiskInfo
        {
            Model = "Example SSD 1000", Manufacturer = "Example", MediaType = "SSD", BusType = "SATA", SizeGb = 953.9,
            SerialNumber = "DEMO-SSD-0001", HealthStatus = "Unhealthy", DeviceNumber = 1, Reliability = DataReliability.Verified
        });

        HealthTelemetryData tel = report.Telemetry!;
        tel.DiskHealth.Add(new DiskHealthTelemetry
        {
            Model = "Example SSD 1000", HealthStatus = "Unhealthy", SmartFailurePredicted = true, WearPercent = 91,
            SmartReliability = DataReliability.Verified, SmartStatusText = tr.Get("common.smartFailed"), TemperatureC = 41, PowerOnHours = 41250
        });
        report.Core.PhysicalDisks.Add(new PhysicalDiskInfo
        {
            Model = "Example SSD 500", Manufacturer = "Example", MediaType = "SSD", BusType = "SATA", SizeGb = 465.8,
            SerialNumber = "DEMO-SSD-0002", HealthStatus = "Warning", DeviceNumber = 2, Reliability = DataReliability.Verified
        });
        tel.DiskHealth.Add(new DiskHealthTelemetry
        {
            Model = "Example SSD 500", HealthStatus = "Warning", SmartReliability = DataReliability.Unavailable,
            SmartStatusText = tr.Get("common.smartUnavailable")
        });
        tel.PendingReboot = true;
        tel.PendingRebootReasons = ["Windows Update"];
        tel.PendingRebootInfo = new PendingRebootDetail { IsRebootPending = true, WindowsUpdate = true, Reasons = ["Windows Update"] };
        tel.BsodEventCount = 1;
        tel.KernelPowerOrBugCheckCount = 2;
        tel.ServiceCrashEventCount = 3;
        tel.ServiceCrashTopServices = ["Example Agent (x3)"];
        tel.RecentImportantEvents =
        [
            new SystemEventRecord
            {
                Timestamp = LocalWallTime(2026, 12, 11, 9, 5), Level = "Error", Source = "disk", EventId = 7, Category = "Disk",
                MessageSummary = "The device has a bad block; İŞLEM <b>başarısız</b> & \"tekrar\"."
            }
        ];
        report.Health = new HealthEvaluator().Evaluate(report.Core, tel, isAdministrator: true, tr);
        return report;
    }

    private static FullDeviceReport LoadSample(ReportMode mode, string language)
    {
        FullDeviceReport report = ReportDiffService.TryLoadJsonReport(Path.Combine(RepoRoot(), "examples", SampleJson))
            ?? throw new InvalidOperationException("The synthetic sample could not be loaded.");
        report.Mode = mode;
        report.LanguageCode = language;
        report.AppVersion = AppInfo.Version;
        return report;
    }

    private static string Render(FullDeviceReport report, string extension)
    {
        var loc = new JsonLocalizer(report.LanguageCode);
        string path = Path.Combine(Path.GetTempPath(), $"sysledger-golden-{Guid.NewGuid():N}{extension}");
        try
        {
            switch (extension)
            {
                case ".json": new JsonReportGenerator().Generate(report, loc, path); break;
                case ".csv": new CsvReportGenerator().Generate(report, loc, path); break;
                default: MoveUpdateDateToThisTimeZone(report); new HtmlReportGenerator().Generate(report, loc, path); break;
            }

            return File.ReadAllText(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // HTML shows this moment in the time zone of the computer; the stored file must fit on every computer.
    private static void MoveUpdateDateToThisTimeZone(FullDeviceReport report)
    {
        if (report.Telemetry?.WindowsUpdateStatus is { LastSuccessfulUpdateDate: { } date } status)
        {
            status.LastSuccessfulUpdateDate = LocalWallTime(date.Year, date.Month, date.Day, date.Hour, date.Minute);
        }
    }

    private static DateTimeOffset LocalWallTime(int year, int month, int day, int hour, int minute) =>
        new(new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Local));

    private static string Normalize(string text) => Regex.Replace(text, "\"exportedAt\": \"[^\"]*\"", "\"exportedAt\": \"\"")
        .Replace("\r\n", "\n", StringComparison.Ordinal)
        .Replace(AppInfo.Version, "0.0.0", StringComparison.Ordinal);

    private static void AssertSame(string expected, string actual, string file)
    {
        string[] want = Normalize(expected).Split('\n');
        string[] have = Normalize(actual).Split('\n');
        for (int i = 0; i < Math.Max(want.Length, have.Length); i++)
        {
            string w = i < want.Length ? want[i] : "(end of file)";
            string h = i < have.Length ? have[i] : "(end of file)";
            Assert.True(w == h, $"{file} differs in line {i + 1}.\nStored: {w}\nNow:    {h}\nIf this is intended, see docs/DEVELOPMENT.md (examples).");
        }
    }

    private static string RepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
