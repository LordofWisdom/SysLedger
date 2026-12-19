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
/// Keeps the synthetic sample reports in <c>examples/</c> reproducible with the current generators.
/// The samples are rebuilt from the synthetic <c>CORP-LT-07</c> JSON snapshot (no live system data is collected).
/// By default the output goes to a temp folder and is only verified; set the environment variable
/// <c>SYSLEDGER_WRITE_EXAMPLES=1</c> to overwrite the files in <c>examples/</c>.
/// </summary>
public sealed class ExampleReportsTests
{
    private const string SourceJson = "CORP-LT-07_Advanced-Health-Audit_EN.json";

    [Fact]
    public void SyntheticExampleReportsRegenerateWithCurrentGenerators()
    {
        string repoRoot = FindRepoRoot();
        string examplesDir = Path.Combine(repoRoot, "examples");
        bool writeInPlace = Environment.GetEnvironmentVariable("SYSLEDGER_WRITE_EXAMPLES") == "1";
        string outDir = writeInPlace ? examplesDir : Path.Combine(Path.GetTempPath(), "sysledger-examples-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outDir);

        try
        {
            string sourcePath = Path.Combine(examplesDir, SourceJson);
            FullDeviceReport advanced = Load(sourcePath, ReportMode.Advanced, "en-US");
            FullDeviceReport onePageEn = Load(sourcePath, ReportMode.OnePageSummary, "en-US");
            FullDeviceReport onePageTr = Load(sourcePath, ReportMode.OnePageSummary, "tr-TR");

            Assert.Equal("CORP-LT-07", advanced.ComputerName);

            var html = new HtmlReportGenerator();
            var pdf = new PdfReportGenerator(html);
            var en = new JsonLocalizer("en-US");
            var tr = new JsonLocalizer("tr-TR");

            // Advanced audit (EN): JSON, HTML, PDF, CSV
            string advJson = Path.Combine(outDir, SourceJson);
            string jsonTemp = advJson + ".tmp";
            new JsonReportGenerator().Generate(advanced, en, jsonTemp);
            html.Generate(advanced, en, Path.Combine(outDir, "CORP-LT-07_Advanced-Health-Audit_EN.html"));
            pdf.Generate(advanced, en, Path.Combine(outDir, "CORP-LT-07_Advanced-Health-Audit_EN.pdf"));
            new CsvReportGenerator().Generate(advanced, en, Path.Combine(outDir, "CORP-LT-07_Advanced-Health-Audit_EN.csv"));
            File.Move(jsonTemp, advJson, overwrite: true);

            // One-page summaries (EN HTML + PDF, TR PDF)
            html.Generate(onePageEn, en, Path.Combine(outDir, "CORP-LT-07_OnePage-Summary_EN.html"));
            string onePageEnPdf = pdf.Generate(onePageEn, en, Path.Combine(outDir, "CORP-LT-07_OnePage-Summary_EN.pdf"));
            string onePageTrPdf = pdf.Generate(onePageTr, tr, Path.Combine(outDir, "CORP-LT-07_TekSayfa-Ozet_TR.pdf"));

            // Round-trip and layout guarantees
            FullDeviceReport? reloaded = ReportDiffService.TryLoadJsonReport(advJson);
            Assert.NotNull(reloaded);
            Assert.Equal(AppInfo.Version, reloaded!.AppVersion);
            Assert.Equal("Demo Technician", reloaded.Handover?.TechnicianName);

            foreach (string onePage in new[] { onePageEnPdf, onePageTrPdf })
            {
                using PdfDocument doc = PdfReader.Open(onePage, PdfDocumentOpenMode.Import);
                Assert.Equal(1, doc.PageCount);
            }

            string advHtml = File.ReadAllText(Path.Combine(outDir, "CORP-LT-07_Advanced-Health-Audit_EN.html"));
            Assert.Contains("Demo Technician", advHtml, StringComparison.Ordinal);
            Assert.Contains(AppInfo.Version, advHtml, StringComparison.Ordinal);
        }
        finally
        {
            if (!writeInPlace)
            {
                try { Directory.Delete(outDir, recursive: true); } catch (IOException) { }
            }
        }
    }

    private static FullDeviceReport Load(string path, ReportMode mode, string language)
    {
        // Separate instance per variant so mode/language changes never leak between outputs.
        FullDeviceReport copy = ReportDiffService.TryLoadJsonReport(path)
            ?? throw new InvalidOperationException($"Synthetic sample JSON could not be loaded: {path}");
        copy.AppVersion = AppInfo.Version;
        copy.Mode = mode;
        copy.LanguageCode = language;
        copy.Handover ??= new CorporateHandoverMetadata();
        copy.Handover.TechnicianName = "Demo Technician";
        copy.Handover.PhysicalCondition = "Good";
        return copy;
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
