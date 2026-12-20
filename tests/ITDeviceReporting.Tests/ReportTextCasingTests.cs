using ITDeviceReporting.Reporting;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>
/// SL-034: PDF card and KPI labels are upper-cased with the report language's culture,
/// so Turkish labels keep the dotted/dotless i distinction ("İşlemci" -> "İŞLEMCİ", "Adı" -> "ADI").
/// </summary>
public class ReportTextCasingTests
{
    [Theory]
    [InlineData("İşlemci", "İŞLEMCİ")]
    [InlineData("Bilgisayar Adı", "BİLGİSAYAR ADI")]
    [InlineData("Genel Sağlık Puanı", "GENEL SAĞLIK PUANI")]
    [InlineData("İşletim Sistemi", "İŞLETİM SİSTEMİ")]
    public void TurkishLabelsUseTurkishCasing(string label, string expected)
    {
        Assert.Equal(expected, ReportTextCasing.ToUpperForLanguage(label, "tr-TR"));
    }

    [Theory]
    [InlineData("Processor", "PROCESSOR")]
    [InlineData("Computer Name", "COMPUTER NAME")]
    [InlineData("Overall Health Score", "OVERALL HEALTH SCORE")]
    public void EnglishLabelsMatchInvariantCasing(string label, string expected)
    {
        Assert.Equal(expected, ReportTextCasing.ToUpperForLanguage(label, "en-US"));
        Assert.Equal(label.ToUpperInvariant(), ReportTextCasing.ToUpperForLanguage(label, "en-US"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("xx-INVALID-CULTURE")]
    public void UnknownOrMissingLanguageFallsBackToInvariant(string? languageCode)
    {
        Assert.Equal("CPU", ReportTextCasing.ToUpperForLanguage("cpu", languageCode));
    }

    /// <summary>
    /// SL-007: every One-Page PDF card title comes from a group.* key and is written in capitals in both languages,
    /// so the card headers look the same ("DEPOLAMA" instead of "Depolama", "SİSTEM DURUMU" instead of a second
    /// "İşletim Sistemi" header).
    /// </summary>
    [Theory]
    [InlineData("tr-TR")]
    [InlineData("en-US")]
    public void OnePageCardTitlesAreCapitalized(string languageCode)
    {
        var loc = new ITDeviceReporting.Localization.JsonLocalizer(languageCode);
        string[] keys = ["group.device", "group.storage", "group.hardware", "group.osSecurity", "group.network", "group.system"];
        foreach (string key in keys)
        {
            string title = loc.Get(key);
            Assert.False(string.IsNullOrWhiteSpace(title), key);
            Assert.NotEqual(key, title);
            Assert.Equal(ReportTextCasing.ToUpperForLanguage(title, languageCode), title);
        }

        Assert.NotEqual(loc.Get("group.system"), loc.Get("nav.section.os"));
    }

    [Fact]
    public void NullOrEmptyTextReturnsEmpty()
    {
        Assert.Equal(string.Empty, ReportTextCasing.ToUpperForLanguage(null, "tr-TR"));
        Assert.Equal(string.Empty, ReportTextCasing.ToUpperForLanguage(string.Empty, "tr-TR"));
    }

    [Fact]
    public void TurkishOutputContainsNoLowercaseI()
    {
        string[] trLabels = ["Bilgisayar Adı", "İşlemci", "Toplam Bellek", "İşletim Sistemi", "Genel Sağlık Puanı"];
        foreach (string label in trLabels)
        {
            string upper = ReportTextCasing.ToUpperForLanguage(label, "tr-TR");
            Assert.DoesNotContain('ı', upper);
            Assert.DoesNotContain('i', upper);
        }
    }
}
