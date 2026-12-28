using System.IO.Compression;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using static ITDeviceReporting.Tests.HandoverTestKit;

namespace ITDeviceReporting.Tests;

/// <summary>A report made without the installed applications says so instead of leaving the section out silently. Synthetic data only.</summary>
public sealed class InstalledSoftwareNoticeTests : IDisposable
{
    private readonly string _dir = NewTempDir();

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static FullDeviceReport Report(string lang, ReportMode mode, bool scanned, int apps = 0) => new()
    {
        Mode = mode,
        LanguageCode = lang,
        GeneratedAt = new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero),
        ComputerName = "CORP-LT-07",
        SoftwareScanEnabled = scanned,
        Core = new CoreInventoryData
        {
            ComputerName = "CORP-LT-07",
            InstalledSoftware = Enumerable.Range(1, apps).Select(i => new InstalledSoftwareInfo { Name = $"Example App {i}", Version = "1.0" }).ToList()
        }
    };

    private string Docx(FullDeviceReport report, JsonLocalizer loc)
    {
        string path = new DocxReportGenerator().Generate(report, loc, Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".docx"));
        using ZipArchive zip = ZipFile.OpenRead(path);
        using var reader = new StreamReader(zip.GetEntry("word/document.xml")!.Open());
        return System.Net.WebUtility.HtmlDecode(reader.ReadToEnd());
    }

    private string Csv(FullDeviceReport report, JsonLocalizer loc) =>
        File.ReadAllText(new CsvReportGenerator().Generate(report, loc, Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".csv")))
            .Replace("\"\"", "\"", StringComparison.Ordinal);

    private static string Html(FullDeviceReport report, JsonLocalizer loc) =>
        System.Net.WebUtility.HtmlDecode(new HtmlReportGenerator().BuildHtml(report, loc));

    [Theory]
    [InlineData("tr-TR", ReportMode.Standard)]
    [InlineData("en-US", ReportMode.Standard)]
    [InlineData("en-US", ReportMode.Advanced)]
    public void ReportWithoutTheScanSaysThatTheOptionWasOff(string lang, ReportMode mode)
    {
        var loc = new JsonLocalizer(lang);
        FullDeviceReport report = Report(lang, mode, scanned: false);
        string note = loc.Get("software.notIncluded");
        Assert.NotEqual("software.notIncluded", note);

        string html = Html(report, loc);
        Assert.Contains("href=\"#software\"", html, StringComparison.Ordinal);
        Assert.Contains(note, html, StringComparison.Ordinal);
        Assert.DoesNotContain($"{loc.Get("nav.section.software")} (0)", html, StringComparison.Ordinal);
        Assert.Contains(note, Docx(report, loc), StringComparison.Ordinal);
        Assert.Contains(note, Csv(report, loc), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void ReportWithTheScanNeverClaimsThatTheOptionWasOff(int apps)
    {
        var loc = new JsonLocalizer("en-US");
        FullDeviceReport report = Report("en-US", ReportMode.Standard, scanned: true, apps);
        string note = loc.Get("software.notIncluded");
        string empty = loc.Get("software.empty");

        foreach (string output in new[] { Html(report, loc), Docx(report, loc), Csv(report, loc) })
        {
            Assert.DoesNotContain(note, output, StringComparison.Ordinal);
            Assert.Equal(apps == 0, output.Contains(empty, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData(false, 0, "software.notIncludedShort")]
    [InlineData(true, 0, "0")]
    [InlineData(true, 3, "3")]
    public void OnePageSummaryShowsTheCountOrThatTheOptionWasOff(bool scanned, int apps, string expected)
    {
        var loc = new JsonLocalizer("en-US");
        string value = expected.StartsWith("software.", StringComparison.Ordinal) ? loc.Get(expected) : expected;

        string html = Html(Report("en-US", ReportMode.OnePageSummary, scanned, apps), loc);

        Assert.Contains($"<tr><th>{loc.Get("nav.section.software")}</th><td>{value}</td></tr>", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("tr-TR", "Yüklü programlar: Kapalı", "Yüklü programlar: Açık")]
    [InlineData("en-US", "Installed programs: Off", "Installed programs: On")]
    public void OptionButtonTextNamesItsState(string lang, string off, string on)
    {
        var loc = new JsonLocalizer(lang);
        Assert.Equal(off, loc.Format("home.toggle.off", loc.Get("home.toggle.software")));
        Assert.Equal(on, loc.Format("home.toggle.on", loc.Get("home.toggle.software")));
    }
}
