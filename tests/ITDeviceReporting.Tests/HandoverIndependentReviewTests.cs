using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using ITDeviceReporting.Core.Handover;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Reporting.Handover;
using static ITDeviceReporting.Tests.HandoverTestKit;

namespace ITDeviceReporting.Tests;

/// <summary>Findings of the independent review before v0.9.6. Synthetic data only.</summary>
public sealed class HandoverIndependentReviewTests : IDisposable
{
    private const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private readonly string _dir = NewTempDir();

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    // ---- Check of Word forms ----------------------------------------------------------------------------------

    private static string Char(string type) => $"<w:r><w:fldChar w:fldCharType=\"{type}\"/></w:r>";
    private static string Instr(string text, string element = "instrText") => $"<w:r><w:{element}>{text}</w:{element}></w:r>";

    [Fact]
    public void FieldNamePutTogetherFromAnotherFieldIsRefused()
    {
        string field = Char("begin") + Instr("D") + Char("begin") + Instr("QUOTE \"DEAUTO\"") + Char("end") + Instr(" demo.exe") + Char("end");
        Assert.Equal(["ActiveContent"], Errors(StandardBody() + $"<w:p>{field}</w:p>"));
    }

    [Fact]
    public void DeletedTextCannotHideTheNameOfAField()
    {
        string field = Char("begin") + $"<w:del>{Instr("DATE", "delInstrText")}</w:del>" + Instr(" DDEAUTO demo") + Char("end");
        Assert.Equal(["ActiveContent"], Errors(StandardBody() + $"<w:p>{field}</w:p>"));
    }

    [Fact]
    public void FieldWithAnotherFieldAsArgumentIsStillAccepted()
    {
        string field = Char("begin") + Instr(" IF ") + Char("begin") + Instr("PAGE") + Char("separate") + "<w:r><w:t>1</w:t></w:r>" + Char("end") +
                       Instr(" = 1 \"first\" \"next\" ") + Char("end");
        Assert.Empty(Errors(StandardBody() + $"<w:p>{field}</w:p>"));
    }

    [Fact]
    public void EmbeddedObjectStoredAsPackageIsRefused()
    {
        const string body = "<w:p><w:r><w:object><o:OLEObject xmlns:o=\"urn:schemas-microsoft-com:office:office\" Type=\"Embed\" ProgID=\"Excel.Sheet.12\"/></w:object></w:r></w:p>";
        Assert.Equal(["ActiveContent"], Errors(StandardBody() + body));
    }

    [Fact]
    public void PictureCannotUseTheAddressOfAHyperlink()
    {
        const string picture = $"<w:p><w:r><w:drawing><a:blip xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"{RelNs}\" r:link=\"rId9\"/></w:drawing></w:r></w:p>";
        const string link = $"<w:p><w:hyperlink xmlns:r=\"{RelNs}\" r:id=\"rId9\"><w:r><w:t>Example</w:t></w:r></w:hyperlink></w:p>";

        Assert.Equal(["ExternalContent"], DocxTemplateEngine.Validate(WithHyperlink(StandardBody() + picture), "form.docx").Errors);
        Assert.Empty(DocxTemplateEngine.Validate(WithHyperlink(StandardBody() + link), "form.docx").Errors);
    }

    [Fact]
    public void RepeatedRowsDoNotRepeatIdsThatMustBeUnique()
    {
        const string extra = "</w:t></w:r><w:bookmarkStart w:id=\"5\" w:name=\"Demo\"/><w:bookmarkEnd w:id=\"5\"/><w:r><w:drawing>" +
            "<wp:inline xmlns:wp=\"http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing\"><wp:docPr id=\"1\" name=\"Demo\"/></wp:inline></w:drawing></w:r><w:r><w:t>";
        string body = Table(Row("NO", "ITEM"), Row("{{#Items}}{{Item.No}}", "{{Item.Name}}MARK{{/Items}}")).Replace("MARK", extra, StringComparison.Ordinal);
        var items = Enumerable.Range(1, 3).Select(i => new Dictionary<string, string> { ["Item.No"] = $"{i}", ["Item.Name"] = $"Item {i}" }).ToList();

        XDocument doc = ReadDocument(DocxTemplateEngine.Fill(BuildDocx(body), new Dictionary<string, string>(), items));

        List<string> pictures = doc.Descendants().Where(e => e.Name.LocalName == "docPr").Select(e => e.Attribute("id")!.Value).ToList();
        Assert.Equal(3, pictures.Count);
        Assert.Equal(3, pictures.Distinct().Count());
        Assert.Single(doc.Descendants(W + "bookmarkStart"));
        Assert.Single(doc.Descendants(W + "bookmarkEnd"));
    }

    // ---- Automatic tagging ------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Unvanı:", "IT Sorumlusu", "{{Recipient.Title}}")]
    [InlineData("Unvanı:", "Teknisyen", "{{Recipient.Title}}")]
    [InlineData("Seri No:", "S/N: OLD-DEMO-1", "{{Device.Serial}}")]
    public void OldValueThatLooksLikeALabelIsReplaced(string label, string old, string expected) =>
        Assert.Equal([$"{label}|{expected}"], Tagged(Row(label, old)));

    [Fact]
    public void PartiesSideBySideKeepTheirOwnColumns()
    {
        Assert.Equal(
            ["Teslim Eden|Teslim Alan", "Adı Soyadı: {{Technician.Name}}|Adı Soyadı: {{Recipient.Name}}", "Unvanı: {{Technician.Title}}|Unvanı: {{Recipient.Title}}"],
            Tagged(Row("Teslim Eden", "Teslim Alan"), Row("Adı Soyadı:", "Adı Soyadı:"), Row("Unvanı:", "Unvanı:")));
    }

    [Fact]
    public void PartiesSideBySideWithValueCellsKeepTheirOwnColumns()
    {
        Assert.Equal(
            ["Teslim Eden||Teslim Alan|", "Adı Soyadı:|{{Technician.Name}}|Adı Soyadı:|{{Recipient.Name}}"],
            Tagged(Row("Teslim Eden", "", "Teslim Alan", ""), Row("Adı Soyadı:", "Old Technician (Demo)", "Adı Soyadı:", "Old Holder (Demo)")));
    }

    [Fact]
    public void PartiesSideBySideOnOneLineKeepTheirOrder()
    {
        byte[] docx = BuildDocx(Para("Teslim Eden          Teslim Alan") + Para("Adı Soyadı:          Adı Soyadı:") + Para("Unvanı:"));
        string[] lines = DocumentText(HandoverTemplateAutoTagger.Apply(docx).Docx).Split('\n');
        Assert.Matches(@"^Adı Soyadı: *\{\{Technician\.Name\}\} +Adı Soyadı: *\{\{Recipient\.Name\}\}$", lines[1]);
        Assert.Equal("Unvanı: {{Recipient.Title}}", lines[2]);
    }

    [Fact]
    public void PhoneInTheFirstColumnIsEquipmentAndIsEmptied()
    {
        List<string> rows = Tagged(Row("EKİPMAN", "SERİ NO"), Row("Laptop", "OLD-DEMO-1"), Row("Telefon", "OLD-DEMO-2"));
        Assert.Equal("|", rows[2]);
    }

    [Fact]
    public void EnglishReturnFormNamesTheRightPersons()
    {
        Assert.Equal(
            ["Returned By:|{{Recipient.Name}}", "Received By:|{{Technician.Name}}"],
            Tagged(Row("Returned By:", "Old Holder (Demo)"), Row("Received By:", "Old Technician (Demo)")));
    }

    [Fact]
    public void EnglishAssignmentFormStaysAsItWas()
    {
        Assert.Equal(
            ["Handed Over By:|{{Technician.Name}}", "Received By:|{{Recipient.Name}}"],
            Tagged(Row("Handed Over By:", ""), Row("Received By:", "")));
    }

    [Fact]
    public void PrintedNoteRowBelowTheEquipmentIsKept()
    {
        List<string> rows = Tagged(
            Row("SIRA NO", "EKİPMAN", "SERİ NO"),
            Row("1", "Old laptop", "OLD-DEMO-1"),
            Row("Açıklama", "Cihaz kurum malıdır.", ""));
        Assert.Equal("Açıklama|Cihaz kurum malıdır.|", rows[2]);
        Assert.DoesNotContain("OLD-DEMO-1", rows[1], StringComparison.Ordinal);
    }

    [Fact]
    public void PrintedStatementAfterAPartyIsKept()
    {
        const string statement = "Teslim Alan: Yukarıda listelenen ekipmanları eksiksiz ve çalışır durumda teslim aldığımı, kurum kurallarına uyacağımı kabul ederim.";
        Assert.Equal(statement, DocumentText(HandoverTemplateAutoTagger.Apply(BuildDocx(Para(statement) + Para("FORM NO:"))).Docx).Split('\n')[0]);
    }

    // ---- Report list and lock ---------------------------------------------------------------------------------

    [Fact]
    public void MissingReportListIsRebuiltFromTheReportFiles()
    {
        var service = new ReportArchiveService();
        AddReport(service, "r1");
        AddReport(service, "r2");
        File.Delete(ReportArchiveService.GetIndexPath(_dir));

        Assert.Equal(["r1", "r2"], service.LoadIndex(_dir).Reports.Select(r => r.Id).Order());
        AddReport(service, "r3");
        Assert.Equal(["r1", "r2", "r3"], service.LoadIndex(_dir).Reports.Select(r => r.Id).Order());
    }

    [Fact]
    public async Task LockHeldByACopyWithMoreRightsIsWaitedFor()
    {
        if (!OperatingSystem.IsWindows()) return;
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(_dir).ToUpperInvariant())))[..16];
        nint handle = CreateClosedMutex($"Local\\ITDeviceReporting_Archive_{hash}");
        Task release = Task.Run(async () =>
        {
            await Task.Delay(400);
            _ = CloseHandle(handle);
        });

        AddReport(new ReportArchiveService(), "r1");

        await release;
        Assert.Single(new ReportArchiveService().LoadIndex(_dir).Reports);
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------

    private static List<string> Errors(string body) => DocxTemplateEngine.Validate(BuildDocx(body), "form.docx").Errors;

    private static List<string> Tagged(params string[] rows) => TableRowTexts(HandoverTemplateAutoTagger.Apply(BuildDocx(Table(rows))).Docx);

    private static byte[] WithHyperlink(string body)
    {
        using var ms = new MemoryStream();
        ms.Write(BuildDocx(body));
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Update, leaveOpen: true))
        using (var writer = new StreamWriter(zip.CreateEntry("word/_rels/document.xml.rels").Open()))
        {
            writer.Write("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                $"<Relationship Id=\"rId9\" Type=\"{RelNs}/hyperlink\" Target=\"https://example.com/demo.png\" TargetMode=\"External\"/></Relationships>");
        }

        return ms.ToArray();
    }

    private void AddReport(ReportArchiveService service, string id)
    {
        ReportArchiveService.EnsureStructure(_dir);
        FullDeviceReport report = CreateReport();
        report.Files = new ReportOutputFiles { ReportId = id, BaseFileName = id, JsonPath = Path.Combine(ReportArchiveService.GetArchiveDirectory(_dir), id + ".json") };
        new ITDeviceReporting.Reporting.JsonReportGenerator().Generate(report, new ITDeviceReporting.Localization.JsonLocalizer("en-US"), report.Files.JsonPath);
        service.RegisterReport(_dir, report);
    }

    /// <summary>A mutex nobody may open, like the one an elevated copy of the program creates for a normal one.</summary>
    private static nint CreateClosedMutex(string name)
    {
        Assert.True(ConvertStringSecurityDescriptorToSecurityDescriptorW("D:P", 1, out nint descriptor, 0));
        var attributes = new SecurityAttributes { Length = Marshal.SizeOf<SecurityAttributes>(), Descriptor = descriptor };
        nint handle = CreateMutexW(ref attributes, 0, name);
        Assert.NotEqual(0, handle);
        _ = LocalFree(descriptor);
        return handle;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public int Length;
        public nint Descriptor;
        public int Inherit;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string text, int revision, out nint descriptor, nint size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint CreateMutexW(ref SecurityAttributes attributes, int owner, string name);

    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int CloseHandle(nint handle);

    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint LocalFree(nint memory);
}
