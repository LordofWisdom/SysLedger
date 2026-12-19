using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ITDeviceReporting.Core;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>
/// Regression tests for the v0.9.4 completion pass: report comparison analysis, technician handover
/// propagation across every output format, localization key coverage, and single-source versioning.
/// </summary>
public sealed partial class V094CompletionTests
{
    // --- Localization coverage: every key referenced in source must exist in both language files ---

    [GeneratedRegex(@"\b(?:Get|Format)\(\s*""([a-zA-Z][a-zA-Z0-9]*(?:\.[a-zA-Z0-9]+)+)""")]
    private static partial Regex LocalizerCallRegex();

    [Fact]
    public void EveryLocalizationKeyReferencedInSourceExistsInBothLanguages()
    {
        string srcRoot = Path.Combine(FindRepoRoot(), "src");
        var usedKeys = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(srcRoot, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
                file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (Match m in LocalizerCallRegex().Matches(File.ReadAllText(file)))
            {
                usedKeys.Add(m.Groups[1].Value);
            }
        }

        Assert.NotEmpty(usedKeys);

        foreach (string lang in new[] { "en-US", "tr-TR" })
        {
            string json = File.ReadAllText(Path.Combine(srcRoot, "Localization", "Resources", $"{lang}.json"));
            using JsonDocument doc = JsonDocument.Parse(json);
            var defined = doc.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            List<string> missing = usedKeys.Where(k => !defined.Contains(k)).ToList();
            Assert.True(missing.Count == 0, $"{lang}.json is missing keys referenced in source: {string.Join(", ", missing)}");
        }
    }

    // --- Single-source versioning ---

    [Fact]
    public void AppInfoVersionMatchesDirectoryBuildProps()
    {
        string props = File.ReadAllText(Path.Combine(FindRepoRoot(), "Directory.Build.props"));
        string declared = XDocument.Parse(props).Descendants("Version").First().Value.Trim();

        Assert.Equal(declared, AppInfo.Version);
        Assert.Equal(AppInfo.Version, new FullDeviceReport().AppVersion);
    }

    // --- Report comparison automated analysis ---

    [Theory]
    [InlineData(DiffChangeKind.Regressed, 0, DiffOverallTrend.Regressed)]
    [InlineData(DiffChangeKind.Improved, 0, DiffOverallTrend.Improved)]
    [InlineData(DiffChangeKind.Regressed, 1, DiffOverallTrend.Mixed)]
    [InlineData(DiffChangeKind.Changed, 0, DiffOverallTrend.Stable)]
    public void BuildAnalysisClassifiesOverallTrend(DiffChangeKind firstKind, int extraImprovements, DiffOverallTrend expected)
    {
        var loc = new JsonLocalizer("en-US");
        var diff = new ReportDiffResult();
        diff.Items.Add(new ReportDiffItem { Category = "X", Field = "A", BaselineValue = "1", CurrentValue = "2", Kind = firstKind });
        for (int i = 0; i < extraImprovements; i++)
        {
            diff.Items.Add(new ReportDiffItem { Category = "X", Field = $"B{i}", BaselineValue = "1", CurrentValue = "2", Kind = DiffChangeKind.Improved });
        }

        DiffAnalysisSummary analysis = ReportDiffService.BuildAnalysis(diff, loc);

        Assert.Equal(expected, analysis.Trend);
        Assert.False(string.IsNullOrWhiteSpace(analysis.Headline));
        Assert.NotEmpty(analysis.Highlights);
        Assert.DoesNotContain("diff.trend", analysis.TrendLabel, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildAnalysisWithNoDifferencesIsStable()
    {
        var loc = new JsonLocalizer("tr-TR");
        DiffAnalysisSummary analysis = ReportDiffService.BuildAnalysis(new ReportDiffResult(), loc);

        Assert.Equal(DiffOverallTrend.Stable, analysis.Trend);
        Assert.Equal(loc.Get("diff.trend.stable"), analysis.TrendLabel);
    }

    [Fact]
    public void CompareDetectsSerialNetworkAndSoftwareChangesAndMarkdownEscapesPipes()
    {
        var loc = new JsonLocalizer("en-US");
        FullDeviceReport baseline = V094ImprovementsTests.BuildSyntheticReport("en-US", "Workgroup");
        FullDeviceReport current = V094ImprovementsTests.BuildSyntheticReport("en-US", "Workgroup");

        current.Core.SerialNumber = "NEW|SERIAL";
        current.Core.NetworkAdapters.Add(new NetworkAdapterInfo
        {
            Name = "Ethernet 2",
            Description = "Realtek USB GbE",
            AdapterCategory = "Physical",
            MediaKind = "Ethernet",
            ConnectionStatus = "Connected",
            IsUp = true
        });
        baseline.Core.NetworkAdapters.Add(new NetworkAdapterInfo
        {
            Name = "Legacy VPN",
            Description = "Contoso VPN Adapter",
            AdapterCategory = "VPN",
            MediaKind = "Virtual",
            ConnectionStatus = "Disconnected"
        });

        var service = new ReportDiffService();
        ReportDiffResult diff = service.Compare(baseline, current, loc);
        string netCat = loc.Get("nav.section.network");

        Assert.Contains(diff.Items, i => i.Field == loc.Get("field.serialNumber") && i.CurrentValue == "NEW|SERIAL");
        Assert.Contains(diff.Items, i => i.Category == netCat && i.Field == "Ethernet 2" && i.Kind == DiffChangeKind.Added);
        Assert.Contains(diff.Items, i => i.Category == netCat && i.Field == "Legacy VPN" && i.Kind == DiffChangeKind.Removed);

        DiffAnalysisSummary analysis = ReportDiffService.BuildAnalysis(diff, loc);
        string md = ReportDiffService.BuildMarkdownSummary(diff, analysis, loc);

        Assert.Contains("|---|", md);
        Assert.Contains("NEW/SERIAL", md);
        Assert.DoesNotContain("NEW|SERIAL", md);
    }

    // --- Technician handover propagation across all report formats ---

    private static CorporateHandoverMetadata SampleHandover() => new()
    {
        AssetTag = "IT-0042",
        AssignedTo = "Demo Employee",
        TechnicianName = "Demo Technician",
        PhysicalCondition = "MinorWear",
        Notes = "Small scratch on lid"
    };

    [Theory]
    [InlineData("en-US")]
    [InlineData("tr-TR")]
    public void HandoverRowsIncludeTechnicianAndLocalizedPhysicalCondition(string lang)
    {
        var loc = new JsonLocalizer(lang);
        List<(string Key, string Value)> rows = HtmlReportGenerator.BuildHandoverRows(SampleHandover(), loc);

        Assert.Contains(rows, r => r.Key == loc.Get("handover.technicianName") && r.Value == "Demo Technician");
        string condition = loc.Get("handover.condition.minorWear");
        Assert.False(string.IsNullOrWhiteSpace(condition));
        Assert.DoesNotContain("handover.", condition, StringComparison.Ordinal);
        Assert.Contains(rows, r => r.Key == loc.Get("handover.physicalCondition") && r.Value == condition);

        Assert.Empty(HtmlReportGenerator.BuildHandoverRows(null, loc));
        Assert.Empty(HtmlReportGenerator.BuildHandoverRows(new CorporateHandoverMetadata(), loc));
    }

    [Fact]
    public void StandardReportFormatsAllIncludeTechnicianHandover()
    {
        var loc = new JsonLocalizer("en-US");
        FullDeviceReport report = V094ImprovementsTests.BuildSyntheticReport("en-US", "Workgroup");
        report.Handover = SampleHandover();

        string html = new HtmlReportGenerator().BuildHtml(report, loc);
        Assert.Contains("Demo Technician", html);
        Assert.Contains(loc.Get("handover.condition.minorWear"), html);

        string csv = new CsvReportGenerator().BuildCsv(report, loc);
        Assert.Contains("Demo Technician", csv);
        Assert.Contains(loc.Get("handover.label"), csv);
        Assert.DoesNotContain("net.col.", csv, StringComparison.Ordinal);

        string tempDir = Path.Combine(Path.GetTempPath(), "SysLedgerTest_Handover_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempDir);
        try
        {
            string docxPath = new DocxReportGenerator().Generate(report, loc, Path.Combine(tempDir, "report.docx"));
            using (ZipArchive zip = ZipFile.OpenRead(docxPath))
            {
                ZipArchiveEntry entry = zip.GetEntry("word/document.xml") ?? throw new InvalidOperationException("document.xml missing");
                using var reader = new StreamReader(entry.Open());
                string xml = reader.ReadToEnd();
                Assert.Contains("Demo Technician", xml);
                Assert.DoesNotContain("serial.verificationLabel", xml, StringComparison.Ordinal);
                Assert.DoesNotContain("serial.sourcesChecked", xml, StringComparison.Ordinal);
            }

            string pdfPath = new PdfReportGenerator(new HtmlReportGenerator()).Generate(report, loc, Path.Combine(tempDir, "report.pdf"));
            Assert.True(PdfReportGenerator.IsValidPdfFile(pdfPath));
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("tr-TR")]
    public void OnePageWithFilledHandoverMarksConditionAndStaysOnePage(string lang)
    {
        var loc = new JsonLocalizer(lang);
        FullDeviceReport report = V094ImprovementsTests.BuildSyntheticReport(lang, "Workgroup");
        report.Mode = ReportMode.OnePageSummary;
        report.Handover = SampleHandover();
        report.Handover.Notes = string.Concat(Enumerable.Repeat("Very long handover note that must be truncated safely. ", 12));

        var htmlGen = new HtmlReportGenerator();
        string html = htmlGen.BuildOnePageSummaryHtml(report, loc);
        Assert.Contains("op-box-checked", html);
        Assert.Contains("Demo Technician", html);

        string tempDir = Path.Combine(Path.GetTempPath(), "SysLedgerTest_OnePageHandover_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempDir);
        try
        {
            string pdfPath = new PdfReportGenerator(htmlGen).Generate(report, loc, Path.Combine(tempDir, "onepage.pdf"));
            using PdfDocument pdfDoc = PdfReader.Open(pdfPath, PdfDocumentOpenMode.Import);
            Assert.Equal(1, pdfDoc.PageCount);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public void MaskingRedactsTechnicianName()
    {
        FullDeviceReport report = V094ImprovementsTests.BuildSyntheticReport("en-US", "Workgroup");
        report.Handover = SampleHandover();

        SensitiveDataMasker.Apply(report);

        Assert.NotEqual("Demo Technician", report.Handover!.TechnicianName);
        Assert.Equal("MinorWear", report.Handover.PhysicalCondition);
    }

    // --- Software category statistics match per-row categories even when Category is not pre-populated ---

    [Fact]
    public void SoftwareSummaryCategorizesUncategorizedRowsConsistently()
    {
        var apps = new List<InstalledSoftwareInfo>
        {
            new() { Name = "Google Chrome", Publisher = "Google LLC", Architecture = "64-bit", Scope = "System", Category = string.Empty },
            new() { Name = "Docker Desktop", Publisher = "Docker Inc.", Architecture = "64-bit", Scope = "System", Category = string.Empty }
        };

        SoftwareInventorySummary summary = SoftwareCategorizer.BuildSummary(apps);

        Assert.Equal(1, summary.CategoryCounts[SoftwareCategorizer.CatBrowsers]);
        Assert.Equal(1, summary.CategoryCounts[SoftwareCategorizer.CatVirtualization]);
        Assert.False(summary.CategoryCounts.ContainsKey(SoftwareCategorizer.CatOther));
    }

    private static string FindRepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root (Directory.Build.props) not found.");
    }
}
