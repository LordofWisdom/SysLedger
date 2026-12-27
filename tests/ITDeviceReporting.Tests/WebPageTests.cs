using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ITDeviceReporting.Tests;

/// <summary>Keeps the promises of the web page in <c>site/</c>: no tracking, both languages alike, the right version.</summary>
public class WebPageTests
{
    private static readonly string Root = SchemaContractTests.FindRepoRoot();

    public static TheoryData<string, string> Pages => new()
    {
        { "site/index.html", "https://lordofwisdom.github.io/SysLedger/" },
        { "site/tr/index.html", "https://lordofwisdom.github.io/SysLedger/tr/" }
    };

    private static string Read(string path) => File.ReadAllText(Path.Combine(Root, path));

    [Theory]
    [MemberData(nameof(Pages))]
    public void PageLoadsNothingFromElsewhereAndRunsNoScript(string path, string address)
    {
        string html = Read(path);

        Assert.Contains($"<link rel=\"canonical\" href=\"{address}\">", html);
        Assert.Contains("default-src 'none'", html);
        Assert.Empty(Regex.Matches(html, "(?:src|srcset)=\"https?:"));
        Assert.Empty(Regex.Matches(html, "<script(?! type=\"application/ld\\+json\")"));
        Assert.Empty(Regex.Matches(html, "<(iframe|form|object|embed)|\\son\\w+=|style=\""));
        Assert.DoesNotContain("url(", Read("site/style.css"));
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public void StructuredDataMatchesTheProgram(string path, string address)
    {
        string json = Regex.Match(Read(path), "<script type=\"application/ld\\+json\">(.*?)</script>", RegexOptions.Singleline).Groups[1].Value;
        using JsonDocument data = JsonDocument.Parse(json);
        string version = XDocument.Load(Path.Combine(Root, "Directory.Build.props")).Descendants("Version").Single().Value;

        Assert.Equal(version, data.RootElement.GetProperty("softwareVersion").GetString());
        Assert.Equal(address, data.RootElement.GetProperty("url").GetString());
        Assert.False(data.RootElement.TryGetProperty("aggregateRating", out _), "There are no ratings to report.");
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public void SearchResultTextsFitAndPicturesAreDescribed(string path, string address)
    {
        string html = Read(path);
        string title = Regex.Match(html, "<title>(.*?)</title>").Groups[1].Value;
        string description = Regex.Match(html, "<meta name=\"description\" content=\"(.*?)\">").Groups[1].Value;

        Assert.InRange(title.Length, 20, 70);
        Assert.InRange(description.Length, 80, 165);
        Assert.Single(Regex.Matches(html, "<h1>"));
        Assert.All(Regex.Matches(html, "<img [^>]*>"), image => Assert.Contains(" alt=\"", image.Value));
        Assert.Contains($"<loc>{address}</loc>", Read("site/sitemap.xml"));
    }

    [Fact]
    public void BothLanguagesHaveTheSameSections()
    {
        static string[] Outline(string html) => Regex.Matches(html, "id=\"([a-z]+)\"|<(h2|h3|dt|summary)>").Select(m => m.Value).ToArray();

        Assert.Equal(Outline(Read("site/index.html")), Outline(Read("site/tr/index.html")));
    }
}
