using System.IO.Compression;
using System.Text;
using ITDeviceReporting.Core.Handover;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using ITDeviceReporting.Reporting.Handover;
using ITDeviceReporting.Security;
using static ITDeviceReporting.Tests.HandoverTestKit;

namespace ITDeviceReporting.Tests;

/// <summary>Findings of the review before v0.9.6: Word forms, automatic tagging and the report archive. Synthetic data only.</summary>
public sealed class HandoverReleaseReviewTests : IDisposable
{
    private const string StrictW = "http://purl.oclc.org/ooxml/wordprocessingml/main";
    private static readonly JsonLocalizer Loc = new("en-US");
    private readonly string _dir = NewTempDir();

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void StrictFormatIsRefusedInsteadOfLeavingItsTagsUnfilled()
    {
        byte[] docx = Edit(BuildDocx(StandardBody()), "word/document.xml", xml => xml.Replace(W.NamespaceName, StrictW, StringComparison.Ordinal));
        Assert.Equal(["StrictFormat"], DocxTemplateEngine.Validate(docx, "form.docx").Errors);
    }

    [Fact]
    public void PartWithAnotherExtensionCannotHideAField()
    {
        byte[] docx = Edit(BuildDocx(StandardBody()), "[Content_Types].xml", xml => xml.Replace("</Types>",
            "<Override PartName=\"/word/notes.dat\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.footnotes+xml\"/></Types>",
            StringComparison.Ordinal));
        docx = Edit(docx, "word/notes.dat", _ => $"<w:footnotes xmlns:w=\"{W}\"><w:footnote><w:p><w:fldSimple w:instr=\"DDEAUTO cmd\"/></w:p></w:footnote></w:footnotes>");
        Assert.Equal(["NotDocx"], DocxTemplateEngine.Validate(docx, "form.docx").Errors);
    }

    [Theory]
    [InlineData("INCLUDEPICTURE \"https://example.com/logo.png\" \\d")]
    [InlineData("INCLUDETEXT \"\\\\\\\\server\\\\share\\\\demo.docx\"")]
    [InlineData("DATABASE \\d \"C:\\\\Demo\\\\list.mdb\"")]
    public void FieldThatLoadsAnotherFileIsRefused(string instruction)
    {
        byte[] docx = BuildDocx(StandardBody() + $"<w:p><w:fldSimple w:instr=\"{instruction.Replace("\"", "&quot;", StringComparison.Ordinal)}\"/></w:p>");
        Assert.Equal(["ExternalContent"], DocxTemplateEngine.Validate(docx, "form.docx").Errors);
    }

    [Theory]
    [InlineData("Teslim Alanın Adı Soyadı:", "{{Recipient.Name}}")]
    [InlineData("Unvanı:", "{{Recipient.Title}}")]
    [InlineData("Seri No:", "{{Device.Serial}}")]
    public void OldValueInTheCellNextToTheLabelIsReplaced(string label, string expected)
    {
        byte[] docx = BuildDocx(Table(Row(label, "Old Holder (Demo)")));

        string text = DocumentText(HandoverTemplateAutoTagger.Apply(docx).Docx);

        Assert.DoesNotContain("Old Holder", text, StringComparison.Ordinal);
        Assert.Contains(expected, text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Kurum Adı:", "Example Holding Ltd")]
    [InlineData("Teslim Yeri:", "Example Street 1")]
    public void PrintedOrganizationNextToItsLabelStays(string label, string printed)
    {
        byte[] docx = BuildDocx(Table(Row(label, printed)));
        Assert.False(HandoverTemplateAutoTagger.Apply(docx).Changed);
    }

    [Fact]
    public void NextLabelInTheRowIsNotTakenForAValue()
    {
        byte[] docx = BuildDocx(Table(Row("Unvanı:", "Departmanı:"), Row("Adı Soyadı:", "İmza")));

        string text = DocumentText(HandoverTemplateAutoTagger.Apply(docx).Docx);

        Assert.Contains("Departmanı: {{Department}}", text, StringComparison.Ordinal);
        Assert.Contains("İmza", text, StringComparison.Ordinal);
    }

    [Fact]
    public void DamagedListIsNotReplacedWhileAReportFileIsLocked()
    {
        string root = Path.Combine(_dir, "archive");
        var service = new ReportArchiveService();
        ReportArchiveEntry first = AddReport(service, root, "r1", "first");
        AddReport(service, root, "r2", "second");
        File.WriteAllText(ReportArchiveService.GetIndexPath(root), "{damaged");

        using (new FileStream(first.JsonPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(() => service.RenameReport(root, "r2", "Renamed"));
        }

        Assert.Equal(["r1", "r2"], service.LoadIndex(root).Reports.Select(r => r.Id).Order());
    }

    [Fact]
    public void MacroTypeWrittenWithAnEntityIsRecognized()
    {
        byte[] docx = Edit(BuildDocx(StandardBody(), macroContentType: true), "[Content_Types].xml",
            xml => xml.Replace("macroEnabled", "macro&#69;nabled", StringComparison.Ordinal));
        Assert.Equal(["MacroEnabled"], DocxTemplateEngine.Validate(docx, "form.docx").Errors);
    }

    [Fact]
    public void FormsSavedAtTheSameTimeAreAllInTheRegister()
    {
        const int forms = 24;
        var updated = new bool[forms];
        Parallel.For(0, forms, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            HandoverRecord record = HandoverRecordFactory.Create(CreateReport(), new HandoverFormRequest(), Loc);
            HandoverLedger.SaveRecord(_dir, record, $"form{i}", out updated[i]);
        });

        Assert.All(updated, Assert.True);
        Assert.Equal(forms + 1, ParseCsv(File.ReadAllText(Path.Combine(_dir, HandoverLedger.RecordsCsvName))).Count);
    }

    [Fact]
    public void RecordThatAnotherCopyIsStillWritingIsWaitedFor()
    {
        HandoverRecord Create() => HandoverRecordFactory.Create(CreateReport(), new HandoverFormRequest(), Loc);
        string first = HandoverLedger.SaveRecord(_dir, Create(), "form1");

        var busy = new FileStream(first, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        // Own thread: the shared pool can be fully used by other tests on a computer with few cores.
        var release = new Thread(() =>
        {
            Thread.Sleep(120);
            busy.Dispose();
        });
        release.Start();
        HandoverLedger.SaveRecord(_dir, Create(), "form2", out bool updated);
        release.Join();

        Assert.True(updated);
        Assert.Equal(3, ParseCsv(File.ReadAllText(Path.Combine(_dir, HandoverLedger.RecordsCsvName))).Count);
    }

    [Fact]
    public void FileThatCannotBeWrittenInFullIsRemovedButAnExistingOneIsKept()
    {
        string path = Path.Combine(_dir, "form.docx");
        Assert.Throws<IOException>(() => PathSecurity.WriteNewFile(path, stream =>
        {
            stream.Write(new byte[100]);
            throw new IOException("disk full");
        }));
        Assert.False(File.Exists(path));

        File.WriteAllText(path, "earlier form");
        Assert.ThrowsAny<IOException>(() => PathSecurity.WriteNewFile(path, stream => stream.WriteByte(1)));
        Assert.Equal("earlier form", File.ReadAllText(path));
    }

    private static byte[] Edit(byte[] docx, string name, Func<string, string> change)
    {
        using var ms = new MemoryStream();
        ms.Write(docx);
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Update, leaveOpen: true))
        {
            string old = string.Empty;
            if (zip.GetEntry(name) is { } entry)
            {
                using (var reader = new StreamReader(entry.Open(), Encoding.UTF8)) old = reader.ReadToEnd();
                entry.Delete();
            }

            using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
            writer.Write(change(old));
        }

        return ms.ToArray();
    }

    private static ReportArchiveEntry AddReport(ReportArchiveService service, string root, string id, string name)
    {
        ReportArchiveService.EnsureStructure(root);
        FullDeviceReport report = CreateReport();
        report.Files = new ReportOutputFiles
        {
            ReportId = id,
            BaseFileName = name,
            OutputDirectory = root,
            JsonPath = Path.Combine(ReportArchiveService.GetArchiveDirectory(root), name + ".json"),
        };
        new JsonReportGenerator().Generate(report, Loc, report.Files.JsonPath);
        return service.RegisterReport(root, report);
    }
}
