using System.Security.Cryptography;
using System.Text;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using ITDeviceReporting.Security;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>Sharing a finished report without identifying data. All values are synthetic.</summary>
public sealed class MaskedReportCopyTests : IDisposable
{
    private static readonly byte[] Key = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
    private static readonly string[] Secrets = ["CORP-LT-07", "demo.user", "PF4X9012-DEMO", "corp.example.local", "Example Holding Ltd"];

    private readonly string _root = Path.Combine(Path.GetTempPath(), "SL_Share_" + Guid.NewGuid().ToString("N"));

    public MaskedReportCopyTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string SaveReport(ReportMode mode, string language)
    {
        var report = new FullDeviceReport
        {
            Mode = mode,
            LanguageCode = language,
            GeneratedAt = new DateTimeOffset(2026, 12, 28, 10, 0, 0, TimeSpan.Zero),
            ComputerName = "CORP-LT-07",
            TargetUser = @"CORP\demo.user",
            Core = new CoreInventoryData
            {
                ComputerName = "CORP-LT-07",
                ActiveUser = @"CORP\demo.user",
                Manufacturer = "Dell Inc.",
                Model = "Latitude 7440",
                SerialNumber = "PF4X9012-DEMO",
                CpuName = "Intel Core i7-1365U",
                OsCaption = "Windows 11 Pro",
            },
        };
        report.Core.Security.JoinStatusText = "Active Directory Domain (corp.example.local)";
        report.Core.Security.WorkplaceTenantName = "Example Holding Ltd";
        report.Warnings.Add(new CollectionWarning { Reason = "Query on CORP-LT-07 for demo.user was slow" });

        string path = Path.Combine(_root, "CORP-LT-07_Report.json");
        new JsonReportGenerator().Generate(report, new JsonLocalizer(language), path);
        return path;
    }

    private static void AssertNoSecrets(string text)
    {
        foreach (string secret in Secrets) Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(ReportMode.OnePageSummary, "tr-TR")]
    [InlineData(ReportMode.Standard, "tr-TR")]
    [InlineData(ReportMode.Advanced, "en-US")]
    public void SharedCopyShowsNoIdentifyingData(ReportMode mode, string language)
    {
        string json = SaveReport(mode, language);
        Assert.Contains("CORP-LT-07", File.ReadAllText(json), StringComparison.Ordinal);

        string pdf = MaskedReportCopy.Create(_root, json, Key);

        Assert.Equal(MaskedReportCopy.DirectoryIn(_root), Path.GetDirectoryName(pdf));
        Assert.StartsWith("HOST-", Path.GetFileName(pdf), StringComparison.Ordinal);
        byte[] bytes = File.ReadAllBytes(pdf);
        AssertNoSecrets(Encoding.Latin1.GetString(bytes));
        AssertNoSecrets(Encoding.BigEndianUnicode.GetString(bytes));

        // The page text of a PDF is compressed, so the values are checked in the page that the PDF is made from
        FullDeviceReport masked = MaskedReportCopy.ReadMasked(_root, json, Key);
        Assert.True(masked.IsMasked);
        string html = Path.Combine(_root, "check.html");
        new HtmlReportGenerator().Generate(masked, new JsonLocalizer(language), html);
        AssertNoSecrets(File.ReadAllText(html));
    }

    [Fact]
    public void SharedCopyLeavesTheReportAsItIs()
    {
        string json = SaveReport(ReportMode.Standard, "en-US");
        byte[] before = SHA256.HashData(File.ReadAllBytes(json));

        string first = MaskedReportCopy.Create(_root, json, Key);
        string second = MaskedReportCopy.Create(_root, json, Key);

        Assert.Equal(before, SHA256.HashData(File.ReadAllBytes(json)));
        Assert.NotEqual(first, second);
        Assert.True(File.Exists(first));
    }

    [Fact]
    public void SharedCopyIsRefusedForFilesOutsideTheReportFolder()
    {
        string json = SaveReport(ReportMode.Standard, "en-US");
        string otherRoot = Path.Combine(_root, "Other");
        Directory.CreateDirectory(otherRoot);

        Assert.Throws<FileNotFoundException>(() => MaskedReportCopy.Create(otherRoot, json, Key));
        Assert.Empty(Directory.GetFiles(otherRoot, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void SharedCopyIsRefusedWhenTheReportCannotBeRead()
    {
        string json = Path.Combine(_root, "broken.json");
        File.WriteAllText(json, "{ not a report");

        Assert.ThrowsAny<Exception>(() => MaskedReportCopy.Create(_root, json, Key));
        Assert.False(Directory.Exists(MaskedReportCopy.DirectoryIn(_root)));
    }

    [Fact]
    public void MailDraftCannotGainRecipientsOrAttachments()
    {
        string draft = ExternalLinkGuard.MailDraft("Report & cc=x@example.com?attach=C:\\a", "Line 1\r\nLine 2 & bcc=y@example.com");

        Assert.StartsWith("mailto:?subject=", draft, StringComparison.Ordinal);
        Assert.Equal(1, draft.Count(c => c == '&'));
        Assert.Equal(1, draft.Count(c => c == '?'));
        Assert.DoesNotContain("@", draft, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", draft, StringComparison.Ordinal);
    }

    [Fact]
    public void SameFileIsRecognizedInAnotherSpelling()
    {
        string file = Path.Combine(_root, "Report.pdf");

        Assert.True(PathSecurity.IsSameFile(file, Path.Combine(_root, "x", "..", "REPORT.PDF")));
        Assert.False(PathSecurity.IsSameFile(file, Path.Combine(_root, "Report2.pdf")));
    }
}
