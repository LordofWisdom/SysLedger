using System.IO.Compression;
using System.Text;
using ITDeviceReporting.Core.Handover;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using ITDeviceReporting.Reporting.Handover;
using static ITDeviceReporting.Tests.HandoverTestKit;

namespace ITDeviceReporting.Tests;

/// <summary>Findings of the review of the handover forms, the register and the report archive. Synthetic data only.</summary>
public sealed class HandoverArchiveReviewTests : IDisposable
{
    private const string RelTypes = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private static readonly JsonLocalizer Loc = new("en-US");
    private readonly string _dir = NewTempDir();

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void FieldClearedByTheTechnicianStaysEmpty()
    {
        FullDeviceReport report = CreateReport();
        report.Handover!.RecipientTitle = "Demo Manager";
        var cleared = new HandoverFormRequest { RecipientName = "Alex Rivera (Demo)", RecipientTitle = "", Department = "" };

        HandoverRecord record = HandoverRecordFactory.Create(report, cleared, Loc);

        Assert.Equal(string.Empty, record.RecipientTitle);
        Assert.Equal(string.Empty, record.Department);
        Assert.Equal("Example Holding Ltd", record.Organization); // not given at all: taken from the report
    }

    [Fact]
    public void ItemTableInsideALayoutTableDoesNotRepeatTheLayout()
    {
        string inner = Table(Row("NO", "ITEM"), Row("{{#Items}}{{Item.No}}", "{{Item.Name}}{{/Items}}"));
        byte[] docx = BuildDocx($"<w:tbl><w:tr><w:tc>{Para("FORM NO: {{Device.Name}}")}{inner}{Para("Signature")}</w:tc></w:tr></w:tbl>");
        Assert.True(DocxTemplateEngine.Validate(docx, "form.docx").IsValid);

        string text = DocumentText(DocxTemplateEngine.Fill(docx, new Dictionary<string, string> { ["Device.Name"] = "CORP-LT-07" }, Items(3)));

        Assert.Equal(1, Count(text, "FORM NO:"));
        Assert.Equal(1, Count(text, "Signature"));
        foreach (string name in new[] { "Item 1", "Item 2", "Item 3" }) Assert.Equal(1, Count(text, name));
    }

    [Theory]
    [InlineData("<w:drawing/>")]
    [InlineData("<w:pict/>")]
    [InlineData("<w:sym w:font=\"Wingdings\" w:char=\"F0A8\"/>")]
    public void RowWithAPictureIsNotTreatedAsABlankRow(string content)
    {
        string picture = $"<w:tr><w:tc><w:p><w:r>{content}</w:r></w:p></w:tc><w:tc>{Para("")}</w:tc></w:tr>";
        byte[] docx = BuildDocx(Table(Row("{{#Items}}{{Item.No}}", "{{Item.Name}}{{/Items}}"), picture));

        byte[] filled = DocxTemplateEngine.Fill(docx, new Dictionary<string, string>(), Items(3));

        Assert.Equal(4, ReadDocument(filled).Descendants(W + "tr").Count());
    }

    [Theory]
    [InlineData("PAGE", "DDEAUTO cmd \"/c calc\"")]
    [InlineData("DATE", " DDE Excel Sheet1 R1C1")]
    [InlineData("PAGE", "LINK Excel.Sheet.12 \"C:\\\\Demo\\\\list.xlsx\" \"Sheet1!R1C1\" \\a")]
    public void DangerousFieldAfterAnotherFieldIsRefused(string first, string second)
    {
        byte[] docx = BuildDocx(StandardBody() + $"<w:p>{Field(first)}{Field(second)}</w:p>");
        Assert.False(DocxTemplateEngine.Validate(docx, "form.docx").IsValid);
    }

    [Fact]
    public void DdeFieldSpreadOverTwoParagraphsIsRefused()
    {
        byte[] docx = BuildDocx(StandardBody() +
            "<w:p><w:r><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:instrText>DD</w:instrText></w:r></w:p>" +
            "<w:p><w:r><w:instrText>EAUTO cmd</w:instrText></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r></w:p>");
        Assert.False(DocxTemplateEngine.Validate(docx, "form.docx").IsValid);
    }

    [Fact]
    public void DdeFieldInAFootnoteIsRefused()
    {
        byte[] docx = AddEntry(BuildDocx(StandardBody()), "word/footnotes.xml",
            $"<w:footnotes xmlns:w=\"{W}\"><w:footnote><w:p>{Field("DDEAUTO cmd")}</w:p></w:footnote></w:footnotes>");
        Assert.Contains("ActiveContent", DocxTemplateEngine.Validate(docx, "form.docx").Errors);
    }

    [Fact]
    public void HarmlessFieldsAreAccepted()
    {
        byte[] docx = BuildDocx(StandardBody() +
            $"<w:p>{Field("PAGE")}{Field("HYPERLINK \"https://example.com/dde-link\"")}{Field("DATE \\@ \"dd.MM.yyyy\"")}</w:p>");
        Assert.Empty(DocxTemplateEngine.Validate(docx, "form.docx").Errors);
    }

    [Theory]
    [InlineData("oleObject", "objects/demo.dat")]
    [InlineData("control", "controls/demo.xml")]
    [InlineData("aFChunk", "part.html")]
    public void EmbeddedActivePartIsRefusedWhereverItIsStored(string type, string target)
    {
        byte[] docx = AddEntry(BuildDocx(StandardBody()), "word/_rels/document.xml.rels",
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            $"<Relationship Id=\"rId9\" Type=\"{RelTypes}{type}\" Target=\"{target}\"/></Relationships>");
        docx = AddEntry(docx, "word/" + target, "<x/>");
        Assert.Contains("ActiveContent", DocxTemplateEngine.Validate(docx, "form.docx").Errors);
    }

    [Fact]
    public void EntryLargerThanItClaimsIsNeverUnpackedInFull()
    {
        const int real = 60 * 1024 * 1024;
        using var ms = new MemoryStream();
        ms.Write(BuildDocx(StandardBody()));
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Update, leaveOpen: true))
        {
            using Stream s = zip.CreateEntry("word/media/image1.png", CompressionLevel.Optimal).Open();
            s.Write(new byte[real]);
        }

        byte[] docx = ms.ToArray();
        ReplaceAll(docx, BitConverter.GetBytes(real), BitConverter.GetBytes(1000));

        // The size limits use the declared size, which is safe as long as reading stops there.
        byte[] filled = DocxTemplateEngine.Fill(docx, new Dictionary<string, string>(), Items(1));
        using var result = new ZipArchive(new MemoryStream(filled));
        Assert.Equal(1000, result.GetEntry("word/media/image1.png")!.Length);
    }

    [Fact]
    public void FieldNamedByAnotherFieldIsRefused()
    {
        string nested = "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r>" + Field("QUOTE 68 68 69") +
                        "<w:r><w:instrText> cmd</w:instrText></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";
        Assert.Contains("ActiveContent", DocxTemplateEngine.Validate(BuildDocx(StandardBody() + $"<w:p>{nested}</w:p>"), "form.docx").Errors);
    }

    [Fact]
    public void TwoPartsWithTheSameNameAreRefused()
    {
        byte[] docx = AddEntry(BuildDocx(StandardBody()), "word/Document.xml", "<x/>");
        Assert.Contains("NotDocx", DocxTemplateEngine.Validate(docx, "form.docx").Errors);
    }

    [Fact]
    public void RenameKeepsAllFilesOfAReportUnderOneName()
    {
        string root = Path.Combine(_dir, "archive");
        var service = new ReportArchiveService();
        AddReport(service, root, "r1", "first", withCsv: false);
        AddReport(service, root, "r2", "second", withCsv: true);
        service.RenameReport(root, "r1", "Demo");

        ReportArchiveEntry second = service.RenameReport(root, "r2", "Demo")!;

        Assert.Single(new[] { second.HtmlPath, second.CsvPath, second.JsonPath }.Select(Path.GetFileNameWithoutExtension).Distinct());

        // The list is rebuilt by file name: each report must get its own files back.
        File.WriteAllText(ReportArchiveService.GetIndexPath(root), "{damaged");
        List<ReportArchiveEntry> rebuilt = service.LoadIndex(root).Reports;
        Assert.Equal(string.Empty, rebuilt.Single(r => r.Id == "r1").CsvPath);
        Assert.Equal(second.CsvPath, rebuilt.Single(r => r.Id == "r2").CsvPath);
    }

    [Fact]
    public void SignatureRowsBelowTheEquipmentTableAreKept()
    {
        byte[] docx = BuildDocx(Table(
            Row("SIRA NO", "EKİPMAN", "SERİ NO", "ADET"),
            Row("1", "Old laptop", "OLD-SERIAL-1", "1"),
            Row("", "", "", ""),
            Row("Teslim Eden", "", "Teslim Alan", ""),
            Row("İmza:", "", "İmza:", "")));

        string text = DocumentText(HandoverTemplateAutoTagger.Apply(docx).Docx);

        Assert.DoesNotContain("OLD-SERIAL-1", text, StringComparison.Ordinal);
        Assert.Contains("Teslim Eden", text, StringComparison.Ordinal);
        Assert.Contains("Teslim Alan", text, StringComparison.Ordinal);
        Assert.Equal(2, Count(text, "İmza:"));
    }

    [Fact]
    public void RegisterReportsARecordItCouldNotRead()
    {
        HandoverRecord Record() => HandoverRecordFactory.Create(CreateReport(), new HandoverFormRequest(), Loc);
        string first = HandoverLedger.SaveRecord(_dir, Record(), "first");
        using (new FileStream(first, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            HandoverLedger.SaveRecord(_dir, Record(), "second", out bool updated);
            Assert.False(updated);
        }

        Assert.Equal(2, ParseCsv(File.ReadAllText(Path.Combine(_dir, HandoverLedger.RecordsCsvName))).Count); // header + first form: not shortened
    }

    private static List<Dictionary<string, string>> Items(int count) => Enumerable.Range(1, count)
        .Select(i => new Dictionary<string, string> { ["Item.No"] = $"{i}", ["Item.Name"] = $"Item {i}" }).ToList();

    private static int Count(string text, string part) => text.Split(part).Length - 1;

    private static string Field(string instruction) =>
        "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r>" +
        $"<w:r><w:instrText xml:space=\"preserve\">{instruction.Replace("\"", "&quot;")}</w:instrText></w:r>" +
        "<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r><w:r><w:t>1</w:t></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";

    private static byte[] AddEntry(byte[] docx, string name, string content)
    {
        using var ms = new MemoryStream();
        ms.Write(docx);
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Update, leaveOpen: true))
        using (var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false)))
        {
            w.Write(content);
        }

        return ms.ToArray();
    }

    private static void ReplaceAll(byte[] data, byte[] from, byte[] to)
    {
        for (int i = data.AsSpan().IndexOf(from); i >= 0;)
        {
            to.CopyTo(data, i);
            int next = data.AsSpan(i + to.Length).IndexOf(from);
            i = next < 0 ? -1 : i + to.Length + next;
        }
    }

    private static void AddReport(ReportArchiveService service, string root, string id, string name, bool withCsv)
    {
        ReportArchiveService.EnsureStructure(root);
        FullDeviceReport report = CreateReport();
        string archive = ReportArchiveService.GetArchiveDirectory(root);
        report.Files = new ReportOutputFiles
        {
            ReportId = id,
            BaseFileName = name,
            OutputDirectory = root,
            HtmlPath = Path.Combine(ReportArchiveService.GetHtmlDirectory(root), name + ".html"),
            CsvPath = withCsv ? Path.Combine(archive, name + ".csv") : string.Empty,
            JsonPath = Path.Combine(archive, name + ".json"),
        };
        File.WriteAllText(report.Files.HtmlPath, "<html></html>");
        if (withCsv) File.WriteAllText(report.Files.CsvPath, id);
        new JsonReportGenerator().Generate(report, Loc, report.Files.JsonPath);
        service.RegisterReport(root, report);
    }
}
