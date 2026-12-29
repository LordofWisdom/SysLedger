using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using ITDeviceReporting.App;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.App.Tests;

/// <summary>Colors, styles and texts that WPF would leave out without a word.</summary>
[Collection(AppHost.Name)]
public sealed partial class ResourceTests(AppHost host)
{
    /// <summary>A key that does not exist gives no error in WPF; the color or style is just missing.</summary>
    [Theory]
    [InlineData("Light", false)]
    [InlineData("Dark", false)]
    [InlineData("Light", true)]
    public void EveryResourceExists(string theme, bool contrast)
    {
        string[] used = Sources("*.xaml").SelectMany(file => ResourceName().Matches(File.ReadAllText(file))).Select(m => m.Groups[1].Value).Distinct().ToArray();
        Assert.True(used.Length > 40, $"Only {used.Length} resources were found.");
        host.Styled(Enum.Parse<AppTheme>(theme), () => Assert.DoesNotContain(used, key => System.Windows.Application.Current.TryFindResource(key) is null), contrast);
    }

    /// <summary>With a contrast theme of Windows the program uses the colors of that theme and nothing else.</summary>
    [Fact]
    public void ContrastThemesDecideEveryColor()
    {
        string text = File.ReadAllText(Path.Combine(Folder, "Themes", "HighContrastTheme.xaml"));
        Assert.DoesNotContain("Color=\"#", text, StringComparison.Ordinal);
        Assert.Equal(Keys("LightTheme.xaml"), Keys("HighContrastTheme.xaml"));
        host.Styled(AppTheme.Dark, () => Assert.Equal(SystemColors.WindowColor, ((System.Windows.Media.SolidColorBrush)System.Windows.Application.Current.FindResource("SurfaceBrush")).Color), contrast: true);
    }

    [Fact]
    public void EveryTextExistsInBothLanguages()
    {
        string[] used = Sources("*.*").SelectMany(file => TextKey().Matches(File.ReadAllText(file))).Select(m => m.Groups[1].Value).Distinct().ToArray();
        Assert.True(used.Length > 200, $"Only {used.Length} keys were found.");
        foreach (string language in (string[])["tr-TR", "en-US"])
        {
            var loc = new JsonLocalizer(language);
            Assert.DoesNotContain(used, key => loc.Get(key) == key || loc.Get(key).Length == 0);
        }
    }

    [Fact]
    public void NoTextOfTheMainWindowIsUnused()
    {
        string code = string.Concat(Sources("*.*").Select(File.ReadAllText));
        string texts = File.ReadAllText(Path.Combine(SampleReports.Root(), "src", "Localization", "Resources", "en-US.json"));
        IEnumerable<string> keys = MainKey().Matches(texts).Select(m => m.Groups[1].Value);
        Assert.DoesNotContain(keys, key => !code.Contains(key, StringComparison.Ordinal) && !code.Contains($"\"{key[..(key.LastIndexOf('.') + 1)]}", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void EveryStyleCanBeUsed(string theme) => host.Styled(Enum.Parse<AppTheme>(theme), () =>
    {
        int styles = 0;
        foreach (object key in System.Windows.Application.Current.Resources.MergedDictionaries.SelectMany(d => d.Keys.Cast<object>()).Distinct())
        {
            if (System.Windows.Application.Current.TryFindResource(key) is not Style { TargetType: { IsAbstract: false } type } style || !typeof(Control).IsAssignableFrom(type) || typeof(Window).IsAssignableFrom(type)) continue;
            if (type.GetConstructor(Type.EmptyTypes) is null || Activator.CreateInstance(type) is not Control control) continue;
            control.Style = style;
            control.Measure(new Size(400, 400));
            styles++;
        }

        Assert.True(styles > 20, $"{styles} styles");
    });

    private static string Folder => Path.Combine(SampleReports.Root(), "src", "Application");

    private static IEnumerable<string> Sources(string pattern) => Directory.EnumerateFiles(Folder, pattern, SearchOption.AllDirectories)
        .Where(f => (f.EndsWith(".xaml", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal)) && Path.GetRelativePath(Folder, f).Split(Path.DirectorySeparatorChar)[0] is not ("bin" or "obj"));

    private static string[] Keys(string theme) => KeyName().Matches(File.ReadAllText(Path.Combine(Folder, "Themes", theme))).Select(m => m.Groups[1].Value).Order(StringComparer.Ordinal).ToArray();

    [GeneratedRegex(@"DynamicResource (\w+)\}")]
    private static partial Regex ResourceName();

    [GeneratedRegex("x:Key=\"(\\w+)\"")]
    private static partial Regex KeyName();

    [GeneratedRegex(@"(?:\{s:T |(?:loc|_loc)\.(?:Get|Format)\("")([a-zA-Z]+(?:\.[a-zA-Z0-9]+)+)(?=[""\}])")]
    private static partial Regex TextKey();

    [GeneratedRegex("\"(main\\.[a-zA-Z0-9.]+)\":")]
    private static partial Regex MainKey();
}
