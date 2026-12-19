using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>Clickable software filters in the HTML report and the shared normalisation helpers (synthetic data).</summary>
public sealed class SoftwareFilterHtmlTests
{
    private static FullDeviceReport Report(List<InstalledSoftwareInfo> software) => new()
    {
        Mode = ReportMode.Advanced,
        LanguageCode = "en-US",
        GeneratedAt = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero),
        ComputerName = "SYNTH-01",
        SoftwareScanEnabled = true,
        Core = new CoreInventoryData { ComputerName = "SYNTH-01", InstalledSoftware = software }
    };

    private static List<InstalledSoftwareInfo> Sample() =>
    [
        new() { Name = "Example Browser", Publisher = "Example Corp", Version = "1.0", Architecture = "x64", Scope = "System" },
        new() { Name = "Example Editor", Publisher = " example corp ", Version = "", Architecture = "64-bit", Scope = "User", Category = "Other" },
        new() { Name = "Legacy Tool", Publisher = "", Version = "2.1", Architecture = "x86", Scope = "System" },
    ];

    [Fact]
    public void SummaryCardsChipsAndCellsCarryFilterAttributes()
    {
        string html = new HtmlReportGenerator().BuildHtml(Report(Sample()), new JsonLocalizer("en-US"));

        Assert.Contains("data-sw-reset=\"1\"", html, StringComparison.Ordinal);
        Assert.Contains("class=\"sw-mini\" data-sw-arch=\"64-bit\"", html, StringComparison.Ordinal);
        Assert.Contains("data-sw-ver=\"no\"", html, StringComparison.Ordinal);
        // Publisher chips group case/whitespace variants and expose apps without a publisher.
        Assert.Contains("data-sw-pub=\"example corp\" aria-pressed=\"false\">Example Corp <em>2</em>", html, StringComparison.Ordinal);
        Assert.Contains("data-sw-pub=\"__none__\"", html, StringComparison.Ordinal);
        Assert.Contains("data-publisher=\"example corp\" data-hasver=\"no\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"swCount\"", html, StringComparison.Ordinal);
        Assert.Contains("Showing 3 of 3 applications", html, StringComparison.Ordinal);
    }

    [Fact]
    public void FilterLabelsAreHtmlEncodedInDataAttributes()
    {
        List<InstalledSoftwareInfo> sw = Sample();
        sw[0].Publisher = "\"><script>alert(1)</script>";
        string html = new HtmlReportGenerator().BuildHtml(Report(sw), new JsonLocalizer("en-US"));

        Assert.DoesNotContain("<script>alert(1)</script>", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("x64", "64-bit")]
    [InlineData("AMD64", "64-bit")]
    [InlineData("ARM64", "64-bit")]
    [InlineData("x86", "32-bit")]
    [InlineData("32-bit", "32-bit")]
    [InlineData("", "")]
    [InlineData("IA64", "IA64")]
    public void ArchitectureSpellingsAreNormalised(string input, string expected) =>
        Assert.Equal(expected, SoftwareCategorizer.NormalizeArchitecture(input));

    [Fact]
    public void SummaryCountsLegacyArchitectureSpellingsAndRecategorisesStoredOther()
    {
        SoftwareInventorySummary s = SoftwareCategorizer.BuildSummary(Sample());

        Assert.Equal(2, s.Count64Bit);
        Assert.Equal(1, s.Count32Bit);
        Assert.Equal(SoftwareCategorizer.Categorize("Example Editor", " example corp "), SoftwareCategorizer.ResolveCategory(Sample()[1]));
        Assert.Equal("Browsers", SoftwareCategorizer.ResolveCategory(new InstalledSoftwareInfo { Name = "Google Chrome", Category = "Other" }));
    }

    [Fact]
    public void TopPublishersGroupCaseInsensitively()
    {
        List<(string Publisher, int Count)> top = SoftwareCategorizer.TopPublishers(Sample(), 5);
        (string publisher, int count) = Assert.Single(top);
        Assert.Equal("Example Corp", publisher);
        Assert.Equal(2, count);
    }
}
