using System.Text.RegularExpressions;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>The rules of docs/UI_DESIGN.md that a program can check, so a new window cannot break them unnoticed.</summary>
public sealed class InterfaceRulesTests
{
    public static TheoryData<string> Windows()
    {
        var files = new TheoryData<string>();
        foreach (string file in Directory.EnumerateFiles(ApplicationFolder(), "*.xaml", SearchOption.AllDirectories))
        {
            string name = Path.GetRelativePath(ApplicationFolder(), file);
            if (!name.StartsWith("obj", StringComparison.Ordinal) && !name.StartsWith("bin", StringComparison.Ordinal)) files.Add(name);
        }

        return files;
    }

    [Theory]
    [MemberData(nameof(Windows))]
    public void TextIsNeverSmallerThanTwelve(string file)
    {
        IEnumerable<string> small = Regex.Matches(Read(file), "FontSize(?:=|\" Value=)\"([0-9.]+)\"")
            .Select(m => m.Groups[1].Value)
            .Where(size => double.Parse(size, System.Globalization.CultureInfo.InvariantCulture) < 12);

        Assert.Empty(small);
    }

    /// <summary>A fixed color looks right in one theme only.</summary>
    [Theory]
    [MemberData(nameof(Windows))]
    public void ColorsComeFromTheTheme(string file)
    {
        if (file.EndsWith("LightTheme.xaml", StringComparison.Ordinal) || file.EndsWith("DarkTheme.xaml", StringComparison.Ordinal)) return;

        Assert.DoesNotMatch("(Fill|Stroke|Background|Foreground|BorderBrush|Value)=\"#[0-9A-Fa-f]{3,8}\"", Read(file));
    }

    /// <summary>A name that does not exist gives no error in WPF; the control just has no color.</summary>
    [Theory]
    [MemberData(nameof(Windows))]
    public void EveryThemeColorExists(string file)
    {
        string light = string.Concat(((string[])["LightTheme.xaml", "Controls.xaml", "Parts.xaml"]).Select(name => Read(Path.Combine("Themes", name))));
        IEnumerable<string> missing = Regex.Matches(Read(file), @"DynamicResource (\w+)\}")
            .Select(m => m.Groups[1].Value)
            .Distinct()
            .Where(key => !light.Contains($"x:Key=\"{key}\"", StringComparison.Ordinal));

        Assert.Empty(missing);
    }

    private static string Read(string file) => File.ReadAllText(Path.Combine(ApplicationFolder(), file));

    private static string ApplicationFolder()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "SysLedger.sln"))) folder = folder.Parent;
        Assert.NotNull(folder);
        return Path.Combine(folder.FullName, "src", "Application");
    }
}
