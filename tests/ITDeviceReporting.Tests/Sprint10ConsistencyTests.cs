using System.Globalization;
using System.Text.RegularExpressions;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using ITDeviceReporting.Security;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>Numbers and text rules must not depend on the region set in Windows; exit codes and version order are fixed.</summary>
public sealed class Sprint10ConsistencyTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("sysledger-culture-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData("en-US", ".html")]
    [InlineData("en-US", ".csv")]
    [InlineData("tr-TR", ".html")]
    [InlineData("tr-TR", ".csv")]
    public void AReportIsTheSameInEveryWindowsRegion(string language, string extension)
    {
        string expected = Render("en-US", language, extension);

        // Thai and Arabic regions also use another calendar.
        foreach (string region in new[] { "tr-TR", "de-DE", "th-TH", "ar-SA" })
        {
            Assert.Equal(expected, Render(region, language, extension));
        }
    }

    [Theory]
    [InlineData("tr-TR", "31,5 GB", "31.5 GB")]
    [InlineData("en-US", "31.5 GB", "31,5 GB")]
    public void NumbersFollowTheLanguageOfTheReport(string language, string expected, string other)
    {
        string html = Render("de-DE", language, ".html");

        Assert.Contains(expected, html, StringComparison.Ordinal);
        Assert.DoesNotContain(other, html, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCultureOfTheCallerIsRestored()
    {
        InRegion("de-DE", () =>
        {
            using (ReportCulture.Use(new JsonLocalizer("tr-TR"))) Assert.Equal("tr-TR", CultureInfo.CurrentCulture.Name);
            Assert.Equal("de-DE", CultureInfo.CurrentCulture.Name);
            return 0;
        });
    }

    [Fact]
    public void TheSameSizeInTwoLanguagesIsNoDifference()
    {
        FullDeviceReport a = CreateReport("en-US");
        FullDeviceReport b = CreateReport("tr-TR");
        a.Core.StorageSummary = "Example SSD 953.9 GB";
        b.Core.StorageSummary = "Example SSD 953,9 GB";
        Assert.DoesNotContain(new ReportDiffService().Compare(a, b, new JsonLocalizer("en-US")).Items, i => i.CurrentValue.Contains("953", StringComparison.Ordinal));

        b.Core.StorageSummary = "Example SSD 953,8 GB";
        Assert.Contains(new ReportDiffService().Compare(a, b, new JsonLocalizer("en-US")).Items, i => i.CurrentValue.Contains("953,8", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("-12,5", "\"-12,5\"")]
    [InlineData("-12.5", "\"-12.5\"")]
    [InlineData("-1,2,3", "\"'-1,2,3\"")]
    [InlineData("-1.234,5", "\"'-1.234,5\"")]
    [InlineData("-12,5+1", "\"'-12,5+1\"")]
    [InlineData("-A1", "\"'-A1\"")]
    public void OnlyAPlainNegativeNumberKeepsItsSignInCsv(string value, string expected) =>
        Assert.Equal(expected, SafeTextEncoder.CsvEscape(value));

    [Theory]
    [InlineData(new[] { 12 }, null, 12)]
    [InlineData(new[] { 10, 31 }, null, 20)]
    [InlineData(new[] { -1 }, new[] { 40 }, 40)]
    [InlineData(new int[0], new[] { 0 }, 0)]
    [InlineData(new[] { -1 }, new[] { -1 }, null)]
    [InlineData(new[] { -1, 50 }, null, 50)]
    public void ProcessorLoadIsReadOnceMoreOnlyWhenItIsEmpty(int[] first, int[]? second, int? expected)
    {
        // -1 stands for a value Windows did not give; a missing second answer must not be asked for.
        static IEnumerable<int?> Loads(int[] values) => values.Select(v => v < 0 ? (int?)null : v);
        int reads = 0;

        int? load = CpuLoadRules.Read(Loads(first), () =>
        {
            reads++;
            return Loads(second ?? throw new InvalidOperationException("Not needed."));
        });

        Assert.Equal(expected, load);
        Assert.Equal(second is null ? 0 : 1, reads);
    }

    [Theory]
    [InlineData("0.9.5-beta", "0.9.5", true)]
    [InlineData("0.9.5", "0.9.5-beta", false)]
    [InlineData("0.9.5-beta.1", "0.9.5-beta.2", true)]
    [InlineData("0.9.5-beta.2", "0.9.5-beta.10", true)]
    [InlineData("0.9.5-beta.2", "0.9.5-rc.1", true)]
    [InlineData("0.9.5-beta", "0.9.5-beta.1", true)]
    [InlineData("0.9.5-1", "0.9.5-beta", true)]
    [InlineData("0.9.4", "v0.9.5-rc.1", true)]
    [InlineData("0.9.5-rc.1", "0.9.5-rc.1", false)]
    [InlineData("0.9.6+48905c8", "v0.9.6", false)]
    [InlineData("0.9.6", "v0.9.6+a-b", false)]
    [InlineData("0.9.9", "0.9.10", true)]
    public void VersionsAreOrderedLikeSemanticVersioning(string current, string candidate, bool newer) =>
        Assert.Equal(newer, UpdateCheckService.IsNewerVersion(current, candidate));

    [Fact]
    public void EveryKindOfFailureHasItsExitCode()
    {
        Assert.Equal(1, CodeOf(new InvalidOperationException()));
        Assert.Equal(1, CodeOf(new ArgumentException("a fault in the program, not in the call")));
        Assert.Equal(2, CodeOf(new DirectoryNotFoundException()));
        Assert.Equal(2, CodeOf(Assert.Throws<InvalidRunArgumentException>(() => InvalidRunArgumentException.CheckPath(() => RunResult.ValidatePath(Path.Combine(_folder, "result.txt"))))));
        Assert.Equal(3, CodeOf(new UnauthorizedAccessException()));
        Assert.Equal(3, CodeOf(new IOException()));

        static int CodeOf(Exception error)
        {
            RunResult result = RunResult.Failed("report", error, []);
            SchemaContractTests.AssertValid(Path.Combine(SchemaContractTests.FindRepoRoot(), "docs", "schema", "run-result.v1.json"), result.ToJson());
            return result.ExitCode;
        }
    }

    /// <summary>With a Turkish Windows "i" and "I" are different letters, unless a rule says otherwise.</summary>
    [Fact]
    public void EveryRuleThatIgnoresCaseWorksInTurkishToo()
    {
        foreach ((string file, string line) in SourceLines())
        {
            if (line.Contains("RegexOptions.IgnoreCase", StringComparison.Ordinal) || line.Contains("\"(?i)", StringComparison.Ordinal))
            {
                Assert.True(line.Contains("RegexOptions.CultureInvariant", StringComparison.Ordinal), $"{file}: {line.Trim()}");
            }
        }
    }

    [Fact]
    public void ProgramsAreStartedInCheckedPlacesOnly()
    {
        string[] allowed = ["ShellLauncher.cs", "WmiClient.cs", "ExternalLinkGuard.cs", "SafeProcessRunner.cs"];
        IEnumerable<string> found = SourceLines().Where(l => Regex.IsMatch(l.Line, @"\bProcess\.Start\(")).Select(l => l.File).Distinct();

        Assert.Empty(found.Except(allowed));
    }

    private static IEnumerable<(string File, string Line)> SourceLines()
    {
        string source = Path.Combine(SchemaContractTests.FindRepoRoot(), "src");
        return Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[\\/](bin|obj)[\\/]"))
            .SelectMany(f => File.ReadLines(f).Select(line => (Path.GetFileName(f), line)));
    }

    private static FullDeviceReport CreateReport(string language)
    {
        FullDeviceReport report = HandoverTestKit.CreateReport();
        report.LanguageCode = language;
        report.Mode = ReportMode.Advanced;
        report.GeneratedAt = new DateTimeOffset(2026, 12, 27, 9, 5, 0, TimeSpan.Zero);
        report.Core.LogicalDisks.Clear();
        report.Core.LogicalDisks.Add(new LogicalDiskInfo { DriveLetter = "C:", FreeGb = 31.5, TotalGb = 475.5 });
        return report;
    }

    private string Render(string region, string language, string extension) => InRegion(region, () =>
    {
        FullDeviceReport report = CreateReport(language);
        var loc = new JsonLocalizer(language);
        string path = Path.Combine(_folder, "report" + extension);
        if (extension == ".csv") new CsvReportGenerator().Generate(report, loc, path);
        else new HtmlReportGenerator().Generate(report, loc, path);
        return File.ReadAllText(path);
    });

    private static T InRegion<T>(string region, Func<T> action)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(region);
            return action();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
