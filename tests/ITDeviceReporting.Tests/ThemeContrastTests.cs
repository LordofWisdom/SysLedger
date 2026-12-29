using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>
/// Text must be readable in both themes: at least 4.5:1 for text and 3:1 for the outline of controls
/// (WCAG 2.2, criteria 1.4.3 and 1.4.11). The colors are read from the theme files the application uses.
/// </summary>
public sealed class ThemeContrastTests
{
    private const string White = "#FFFFFF";
    private static readonly string[] Texts = ["TextHeadingBrush", "TextPrimaryBrush", "TextSecondaryBrush", "TextMutedBrush"];
    private static readonly string[] Surfaces = ["AppBgBrush", "SurfaceBrush", "SurfaceAltBrush", "RowSelectedBrush", "RowHoverBrush"];

    private static readonly string[] FocusSurfaces = ["AppBgBrush", "SurfaceBrush", "SurfaceAltBrush", "SurfaceElevatedBrush"];

    private static readonly (string Text, string Background)[] TextPairs =
    [
        .. from text in Texts from surface in Surfaces select (text, surface),
        .. from color in new[] { "Blue", "Green", "Purple", "Amber", "Red" } select ($"Badge{color}FgBrush", $"Badge{color}BgBrush"),
        .. from button in new[] { "PrimaryButtonBrush", "PrimaryHoverBrush", "PrimaryPressedBrush" } select ("OnPrimaryBrush", button),
        .. from surface in new[] { "SurfaceBrush", "SurfaceAltBrush", "AppBgBrush", "RowHoverBrush", "InfoBoxBgBrush" } select ("PrimaryBrush", surface),
        ("CoverTextBrush", "CoverBrush"), ("CoverMutedBrush", "CoverBrush"), ("CoverTextBrush", "CoverHoverBrush"), ("CoverMutedBrush", "CoverHoverBrush"),
        ("TextPrimaryBrush", "InfoBoxBgBrush"), ("TextMutedBrush", "InfoBoxBgBrush"), ("TextMutedBrush", "SurfaceElevatedBrush"), ("TextPrimaryBrush", "SurfaceElevatedBrush"),
        ("OnTonalBrush", "TonalBrush"), ("OnPrimaryBrush", "DangerSolidBrush"), ("OnPrimaryBrush", "DangerSolidHoverBrush"), ("DangerTextBrush", "SurfaceBrush"),
        ("SecondaryBtnFgBrush", "SecondaryBtnBgBrush"), ("SecondaryBtnFgBrush", "SecondaryBtnHoverBrush"), ("InputFgBrush", "InputBgBrush"),
        ("WarningBrush", "SurfaceBrush"), ("WarningBrush", "RowSelectedBrush"), ("SuccessBrush", "SurfaceBrush"), (White, "CoverBrush"),
    ];

    /// <summary>Icons, marks and outlines that carry a meaning.</summary>
    private static readonly (string Mark, string Background)[] MarkPairs =
    [
        ("InputBorderBrush", "InputBgBrush"), ("InputBorderBrush", "SurfaceBrush"), ("InputBorderBrush", "RowHoverBrush"), ("PrimaryButtonBrush", "SurfaceBrush"),
        ("OnPrimaryBrush", "DoneBrush"), ("DoneBrush", "SurfaceBrush"), ("CoverFocusBrush", "CoverBrush"), ("SuccessBrush", "SurfaceAltBrush"), ("WarningBrush", "SurfaceAltBrush"),
        .. from kind in new[] { "KindPageBrush", "KindStandardBrush", "KindAdvancedBrush" } from surface in new[] { "SurfaceBrush", "RowHoverBrush", "RowSelectedBrush", "OnKindBrush" } select (kind, surface),
        .. from surface in FocusSurfaces select ("FocusRingBrush", surface),
    ];

    [Theory]
    [InlineData("LightTheme.xaml")]
    [InlineData("DarkTheme.xaml")]
    public void TextAndControlOutlinesAreReadable(string file)
    {
        Dictionary<string, string> colors = ReadColors(file);
        List<string> tooWeak = TextPairs.Select(p => (p.Text, p.Background, Minimum: 4.5))
            .Concat(MarkPairs.Select(p => (p.Mark, p.Background, 3.0)))
            .Select(p => (p.Item1, p.Item2, p.Item3, Ratio: Contrast(Resolve(p.Item1), Resolve(p.Item2))))
            .Where(p => p.Ratio < p.Item3)
            .Select(p => $"{p.Item1} on {p.Item2}: {p.Ratio:F2}")
            .ToList();

        Assert.True(tooWeak.Count == 0, string.Join(Environment.NewLine, tooWeak));

        string Resolve(string key) => key.StartsWith('#') ? key : colors[key];
    }

    [Fact]
    public void BothThemesDefineTheSameKeys() =>
        Assert.Equal(ReadColors("LightTheme.xaml").Keys.Order(), ReadColors("DarkTheme.xaml").Keys.Order());

    /// <summary>The standard focus rectangle of WPF is black and dotted, so it cannot be seen in the dark theme.</summary>
    [Fact]
    public void EveryClickableStyleShowsTheKeyboardFocus()
    {
        List<string> without = Regex.Matches(ReadTheme("Controls.xaml"), "<Style [^>]*TargetType=\"(Button|ToggleButton|CheckBox|RadioButton|ComboBox|ListViewItem)\"[^>]*>.*?</Style>", RegexOptions.Singleline)
            .Select(m => m.Value)
            .Where(style => !style.Contains("Property=\"FocusVisualStyle\"", StringComparison.Ordinal) && !style[..style.IndexOf('>', StringComparison.Ordinal)].Contains("BasedOn", StringComparison.Ordinal))
            .Select(style => style[..style.IndexOf('>', StringComparison.Ordinal)])
            .ToList();

        Assert.True(without.Count == 0, string.Join(Environment.NewLine, without));
    }

    private static string ReadTheme(string file)
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "SysLedger.sln"))) folder = folder.Parent;
        Assert.NotNull(folder);
        return File.ReadAllText(Path.Combine(folder.FullName, "src", "Application", "Themes", file));
    }

    private static Dictionary<string, string> ReadColors(string file) =>
        Regex.Matches(ReadTheme(file), "x:Key=\"(\\w+)\" Color=\"(#[0-9A-Fa-f]{6})\"").ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);

    private static double Contrast(string first, string second)
    {
        double a = Luminance(first), b = Luminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Luminance(string color)
    {
        double Channel(int start)
        {
            double value = int.Parse(color.AsSpan(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(1) + 0.7152 * Channel(3) + 0.0722 * Channel(5);
    }
}
