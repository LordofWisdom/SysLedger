using System.IO.Compression;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>Program categories are shown in the language of the report; the stored value stays the same in every language.</summary>
public sealed class SoftwareCategoryTextTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("sysledger-category-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void EveryCategoryHasATextInBothLanguages()
    {
        var english = new JsonLocalizer("en-US");
        var turkish = new JsonLocalizer("tr-TR");

        foreach (string category in SoftwareCategorizer.StandardCategories)
        {
            Assert.Equal(category, SoftwareCategorizer.DisplayCategory(category, english));
            string text = SoftwareCategorizer.DisplayCategory(category, turkish);
            Assert.NotEqual(category, text);
            Assert.DoesNotContain("software.category", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AnUnknownCategoryIsShownAsItIsStored() =>
        Assert.Equal("Example Category", SoftwareCategorizer.DisplayCategory("Example Category", new JsonLocalizer("tr-TR")));

    [Theory]
    [InlineData(".html")]
    [InlineData(".csv")]
    [InlineData(".docx")]
    public void ATurkishReportShowsTurkishCategories(string extension)
    {
        string text = Render(extension);

        Assert.Contains("Tarayıcılar", text, StringComparison.Ordinal);
        Assert.Contains("Diğer", text, StringComparison.Ordinal);
        foreach (string shown in new[] { ">Browsers", ">Other", "Browsers:", "Other:", ";Browsers", ",Browsers", ";Other", ",Other" })
        {
            Assert.DoesNotContain(shown, text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheFilterOfTheHtmlReportUsesTheStoredValue()
    {
        string html = Render(".html");

        Assert.Contains("data-category=\"Browsers\"", html, StringComparison.Ordinal);
        Assert.Contains("data-sw-cat=\"Browsers\">Tarayıcılar</button>", html, StringComparison.Ordinal);
        Assert.Contains("<option value=\"Browsers\">Tarayıcılar (1)</option>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCreditNamesTheDeveloperOfTheProgramNotTheAuthorOfTheReport()
    {
        Assert.StartsWith("Geliştiren:", new JsonLocalizer("tr-TR").Get("about.createdBy"), StringComparison.Ordinal);
        Assert.StartsWith("Developed by:", new JsonLocalizer("en-US").Get("about.createdBy"), StringComparison.Ordinal);
    }

    private string Render(string extension)
    {
        var report = new FullDeviceReport
        {
            Mode = ReportMode.Advanced,
            LanguageCode = "tr-TR",
            GeneratedAt = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero),
            ComputerName = "CORP-LT-07",
            SoftwareScanEnabled = true,
            Core = new CoreInventoryData
            {
                ComputerName = "CORP-LT-07",
                InstalledSoftware =
                [
                    new() { Name = "Google Chrome", Publisher = "Google LLC", Version = "1.0", Architecture = "64-bit", Scope = "System", Category = SoftwareCategorizer.CatBrowsers },
                    new() { Name = "Example Tool", Publisher = "Example Holding Ltd", Version = "1.0", Architecture = "64-bit", Scope = "System", Category = SoftwareCategorizer.CatOther }
                ]
            }
        };
        var localizer = new JsonLocalizer("tr-TR");
        string path = Path.Combine(_folder, "report" + extension);
        switch (extension)
        {
            case ".html": return new HtmlReportGenerator().BuildHtml(report, localizer);
            case ".csv": new CsvReportGenerator().Generate(report, localizer, path); return File.ReadAllText(path);
            default:
                new DocxReportGenerator().Generate(report, localizer, path);
                using (ZipArchive zip = ZipFile.OpenRead(path))
                using (var reader = new StreamReader(zip.GetEntry("word/document.xml")!.Open()))
                {
                    return reader.ReadToEnd();
                }
        }
    }
}
