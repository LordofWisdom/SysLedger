using ITDeviceReporting.Localization;
using Xunit;

namespace ITDeviceReporting.Tests;

public sealed class LocalizationTests
{
    [Fact]
    public void TurkishAndEnglishDictionariesHaveIdenticalKeys()
    {
        Dictionary<string, string> tr = JsonLocalizer.LoadResourceDictionary("tr-TR");
        Dictionary<string, string> en = JsonLocalizer.LoadResourceDictionary("en-US");

        Assert.NotEmpty(tr);
        Assert.Equal(tr.Count, en.Count);

        foreach (string key in tr.Keys)
        {
            Assert.True(en.ContainsKey(key), $"Missing key in en-US.json: {key}");
            Assert.False(string.IsNullOrWhiteSpace(tr[key]), $"Empty value in tr-TR.json: {key}");
            Assert.False(string.IsNullOrWhiteSpace(en[key]), $"Empty value in en-US.json: {key}");
        }
    }

    [Fact]
    public void DictionariesContainNoLegacyVersionReferences()
    {
        foreach (string lang in new[] { "tr-TR", "en-US" })
        {
            Dictionary<string, string> dict = JsonLocalizer.LoadResourceDictionary(lang);
            foreach (KeyValuePair<string, string> kv in dict)
            {
                Assert.DoesNotContain("V3", kv.Value, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("V4", kv.Value, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void LanguageSwitchingUpdatesOutputAndPreservesTurkishCharacters()
    {
        var loc = new JsonLocalizer("tr-TR");
        Assert.Equal("Standart Raporlama", loc.Get("mode.standard.title"));
        Assert.Contains("Çevre", loc.Get("nav.section.peripherals"));
        Assert.Contains("Sağlık", loc.Get("nav.section.health"));

        loc.SetLanguage("en-US");
        Assert.Equal("Standard Reporting", loc.Get("mode.standard.title"));
        Assert.Equal("Connected Peripherals", loc.Get("nav.section.peripherals"));
    }
}
