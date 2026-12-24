using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using PdfSharp.Drawing;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>The one-page summary must show every memory module and must never cut a value without saying so.</summary>
public sealed class Sprint07OnePageMemoryTests
{
    // The space the page really has: A4 without margins, header, handover bar, KPI cards and sign-off box.
    private const double ColumnWidth = 268.6;
    private const double ColumnHeight = 587;

    private static RamModuleInfo Module(string slot, double gb, string type = "DDR5", int configured = 5200, int rated = 5600) => new()
    {
        Slot = slot,
        CapacityGb = gb,
        MemoryType = type,
        ConfiguredSpeedMhz = configured,
        SpeedMhz = rated,
        Manufacturer = "Micron Technology",
        PartNumber = "DEMO32G56C46S5"
    };

    private static FullDeviceReport Report(params RamModuleInfo[] modules) => new()
    {
        Mode = ReportMode.OnePageSummary,
        Core = new CoreInventoryData
        {
            ComputerName = "CORP-LT-07",
            RamModules = [.. modules],
            RamModulesSummary = string.Join(" | ", modules.Select(m => $"{m.Slot}: {m.CapacityGb} GB"))
        }
    };

    private static XGraphics Measure(out XFont font)
    {
        PdfFontResolver.EnsureRegistered();
        font = new XFont(PdfFontResolver.SansFamily, 7.2, XFontStyleEx.Regular);
        return XGraphics.CreateMeasureContext(new XSize(595, 842), XGraphicsUnit.Point, XPageDirection.Downwards);
    }

    [Fact]
    public void HtmlSummaryDoesNotDescribeMixedModulesByTheFirstOne()
    {
        string html = new HtmlReportGenerator().BuildOnePageSummaryHtml(
            Report(Module("DIMM0", 16), Module("DIMM1", 8)), new JsonLocalizer("tr-TR"));

        Assert.DoesNotContain("2x 16 GB", html, StringComparison.Ordinal);
        Assert.Contains("16 GB DDR5", html, StringComparison.Ordinal);
        Assert.Contains("8 GB DDR5", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void CutTextEndsWithAnEllipsisInsideTheColumn(int maxLines)
    {
        using XGraphics gfx = Measure(out XFont font);
        const string text = "Controller0-ChannelA-DIMM0: 32 GB DDR5 5200 MHz (Micron) | Controller1-ChannelA-DIMM0: 32 GB DDR5 5200 MHz (Micron)";

        List<string> lines = PdfReportGenerator.WrapText(gfx, text, font, 150, maxLines);

        Assert.Equal(maxLines, lines.Count);
        Assert.EndsWith("\u2026", lines[^1], StringComparison.Ordinal);
        Assert.All(lines, l => Assert.True(gfx.MeasureString(l, font).Width <= 150, l));
    }

    [Fact]
    public void TextThatFitsIsUnchanged()
    {
        using XGraphics gfx = Measure(out XFont font);

        Assert.Equal(["64 GB DDR5"], PdfReportGenerator.WrapText(gfx, "64 GB DDR5", font, 150, 1));
        Assert.Equal("one two three four five six", string.Join(' ', PdfReportGenerator.WrapText(gfx, "one two three four five six", font, 40)));
    }

    [Fact]
    public void EqualModulesAreCountedTogetherWithBothSpeeds()
    {
        CoreInventoryData core = Report(Module("Controller0-ChannelA-DIMM0", 32), Module("Controller1-ChannelA-DIMM0", 32)).Core;

        Assert.Equal("2 × 32 GB DDR5 5200 MHz (Modül: 5600 MHz), Micron Technology DEMO32G56C46S5", RamModuleText.Compact(core, new JsonLocalizer("tr-TR")));
        Assert.Equal("2 × 32 GB DDR5 5200 MHz (Rated: 5600 MHz), Micron Technology DEMO32G56C46S5", RamModuleText.Compact(core, new JsonLocalizer("en-US")));
    }

    [Fact]
    public void UnknownPartsAreLeftOutAndMissingModulesFallBackToTheSummary()
    {
        var loc = new JsonLocalizer("tr-TR");
        RamModuleInfo bare = Module("DIMM0", 16, configured: 0, rated: 0);
        bare.Manufacturer = loc.Get("common.unknown");
        bare.PartNumber = string.Empty;

        Assert.Equal("1 × 16 GB DDR5", RamModuleText.Compact(Report(bare).Core, loc));
        Assert.Equal("32 GB (Onboard)", RamModuleText.Compact(new CoreInventoryData { RamModulesSummary = "32 GB (Onboard)" }, loc));
    }

    [Fact]
    public void PdfSummaryShowsEveryModuleWhenFourDifferentOnesAreInstalled()
    {
        FullDeviceReport report = Report(Module("A", 48), Module("B", 32), Module("C", 16), Module("D", 8, "DDR4", 3200, 3200));
        using XGraphics gfx = Measure(out _);
        List<PdfReportGenerator.OnePageCard> cards = PdfReportGenerator.BuildOnePageLeftCards(report, new JsonLocalizer("tr-TR"));

        int lines = PdfReportGenerator.FitOnePageLines(gfx, ColumnWidth, cards, ColumnHeight);
        string memory = string.Join(' ', PdfReportGenerator.MeasureOnePageRows(gfx, ColumnWidth, cards[^1].Rows, lines).SelectMany(r => r.ValLines));

        foreach (string size in new[] { "48 GB", "32 GB", "16 GB", "8 GB" }) Assert.Contains("1 × " + size, memory, StringComparison.Ordinal);
        Assert.DoesNotContain("…", memory, StringComparison.Ordinal);
    }

    [Fact]
    public void CrowdedColumnShortensValuesInsteadOfDroppingRows()
    {
        using XGraphics gfx = Measure(out _);
        string longValue = string.Join(' ', Enumerable.Repeat("Example adapter", 40));
        List<PdfReportGenerator.OnePageCard> cards = Enumerable.Range(1, 3)
            .Select(i => new PdfReportGenerator.OnePageCard("Card " + i, Enumerable.Range(1, 7).Select(r => ("Row " + r, longValue)).ToList()))
            .ToList();

        int lines = PdfReportGenerator.FitOnePageLines(gfx, ColumnWidth, cards, ColumnHeight);
        double height = cards.Sum(c => 35 + PdfReportGenerator.MeasureOnePageRows(gfx, ColumnWidth, c.Rows, lines).Sum(r => r.Height));

        Assert.InRange(lines, 1, 7);
        Assert.True(height <= ColumnHeight, $"{height} > {ColumnHeight}");
    }
}
