using System.Globalization;
using System.Text;
using System.Text.Json;
using ITDeviceReporting.Core.Handover;
using ITDeviceReporting.Core.Inventory;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using ITDeviceReporting.Reporting.Handover;
using ITDeviceReporting.Security;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Xunit;
using static ITDeviceReporting.Tests.HandoverTestKit;

namespace ITDeviceReporting.Tests;

/// <summary>
/// Sprint-04: handover template engine (SL-041a), handover register (SL-043) and offline inventory export (SL-042).
/// All templates, people and devices are synthetic.
/// </summary>
public sealed class Sprint04HandoverTests
{
    private static readonly JsonLocalizer En = new("en-US");
    private static readonly JsonLocalizer Tr = new("tr-TR");
    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

    private static HandoverFormRequest Request(HandoverFormType type = HandoverFormType.Assign) => new()
    {
        FormType = type,
        FormDate = new DateOnly(2026, 12, 21),
        RecipientName = "Demo  User",
        RecipientTitle = "Analyst",
        TechnicianTitle = "IT Specialist",
        DeliveryLocation = "Head Office",
        ManualItems =
        [
            new HandoverItem { ItemType = HandoverItemType.Mouse, ItemName = "Wireless mouse" },
            new HandoverItem { ItemType = HandoverItemType.Charger, ItemName = "65W adapter", TypeLabel = "Power adapter", Quantity = 0 },
        ],
    };

    // ---------- Template validation ----------

    [Fact]
    public void ValidTemplatePassesAndListsTags()
    {
        DocxTemplateValidationResult v = DocxTemplateEngine.Validate(BuildDocx(StandardBody()), "form.docx");

        Assert.True(v.IsValid, string.Join(", ", v.Errors));
        Assert.True(v.HasItemsBlock);
        Assert.Contains(HandoverTemplateTags.DeliveryLocation, v.FoundTags); // found although split over two runs
        Assert.Contains(HandoverTemplateTags.ItemName, v.FoundTags);
        Assert.Empty(v.UnknownTags);
    }

    [Fact]
    public void UnknownTagIsReported()
    {
        DocxTemplateValidationResult v = DocxTemplateEngine.Validate(BuildDocx(Para("{{Employee.Salary}}")), "form.docx");

        Assert.False(v.IsValid);
        Assert.Contains("Employee.Salary", v.UnknownTags);
        Assert.Contains("UnknownTag:Employee.Salary", v.Errors);
    }

    [Fact]
    public void TagsAreCaseAndTurkishIInsensitive()
    {
        // Word writes the tag in capitals with Turkish dotted I on all-caps lines (seen with a real form).
        byte[] template = BuildDocx(Para("DELIVERY: {{DELİVERYLOCATİON}} NO: {{ device.name }}"));

        DocxTemplateValidationResult v = DocxTemplateEngine.Validate(template, "form.docx");
        Assert.True(v.IsValid, string.Join(", ", v.Errors));

        byte[] filled = DocxTemplateEngine.Fill(template, new Dictionary<string, string>
        {
            [HandoverTemplateTags.DeliveryLocation] = "Head Office",
            [HandoverTemplateTags.DeviceName] = "CORP-LT-07",
        }, []);
        Assert.Equal("DELIVERY: Head Office NO: CORP-LT-07", DocumentText(filled));
    }

    [Theory]
    [InlineData("{{Device Name}}")]
    [InlineData("{{Cihaz.Adı}}")]
    [InlineData("{{}}x{{ }}")]
    public void MalformedTagsAreReportedNotIgnored(string text)
    {
        DocxTemplateValidationResult v = DocxTemplateEngine.Validate(BuildDocx(Para(text)), "form.docx");
        Assert.False(v.IsValid);
        Assert.NotEmpty(v.UnknownTags);
    }

    [Theory]
    [InlineData("form.docm", false, false, "MacroEnabled")]
    [InlineData("form.docx", true, false, "MacroEnabled")]
    [InlineData("form.docx", false, true, "MacroEnabled")]
    [InlineData("form.doc", false, false, "NotDocx")]
    public void MacroOrForeignFilesAreRejected(string name, bool macroContentType, bool addVba, string expected)
    {
        DocxTemplateValidationResult v = DocxTemplateEngine.Validate(BuildDocx(StandardBody(), macroContentType, addVba), name);

        Assert.False(v.IsValid);
        Assert.Contains(expected, v.Errors);
    }

    [Fact]
    public void BrokenZipIsRejected()
    {
        DocxTemplateValidationResult v = DocxTemplateEngine.Validate(Encoding.ASCII.GetBytes("not a zip"), "form.docx");
        Assert.Contains("NotDocx", v.Errors);
    }

    [Fact]
    public void DtdInTemplateIsRejected()
    {
        byte[] docx = BuildDocx(Para("x"));
        // Rebuild with a DOCTYPE (XXE attempt) in document.xml.
        string evil = "<?xml version=\"1.0\"?><!DOCTYPE d [<!ENTITY x SYSTEM \"file:///c:/windows/win.ini\">]>" +
                      $"<w:document xmlns:w=\"{W}\"><w:body><w:p><w:r><w:t>&x;</w:t></w:r></w:p></w:body></w:document>";
        byte[] bad = ReplaceDocument(docx, evil);

        DocxTemplateValidationResult v = DocxTemplateEngine.Validate(bad, "form.docx");
        Assert.False(v.IsValid);
    }

    [Fact]
    public void ItemTagOutsideItemsRowIsAnError()
    {
        DocxTemplateValidationResult v = DocxTemplateEngine.Validate(BuildDocx(Para("{{Item.Name}}")), "form.docx");
        Assert.Contains("ItemTagOutsideBlock:Item.Name", v.Errors);
    }

    [Fact]
    public void ItemsBlockMustCloseInSameRow()
    {
        string body = Table(Row("{{#Items}}{{Item.Name}}"), Row("{{/Items}}"));
        DocxTemplateValidationResult v = DocxTemplateEngine.Validate(BuildDocx(body), "form.docx");
        Assert.Contains("ItemsBlockNotClosedInRow", v.Errors);
    }

    // ---------- Filling ----------

    [Fact]
    public void FillReplacesSplitTagsAndRepeatsItemRowsKeepingTableHeight()
    {
        byte[] template = BuildDocx(StandardBody(emptyRows: 6));
        int rowsBefore = TableRowTexts(template).Count;

        FullDeviceReport report = CreateReport();
        HandoverRecord record = HandoverRecordFactory.Create(report, Request(), En);
        byte[] filled = DocxTemplateEngine.Fill(
            template,
            HandoverRecordFactory.BuildTagValues(record, report, En),
            HandoverRecordFactory.BuildItemRows(record, En));

        string text = DocumentText(filled);
        Assert.Contains("DELIVERY: Head Office", text, StringComparison.Ordinal);
        Assert.Contains("FORM NO: CORP-LT-07", text, StringComparison.Ordinal);
        Assert.Contains("Received by: Demo  User / Analyst", text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{", text, StringComparison.Ordinal);

        List<string> rows = TableRowTexts(filled);
        Assert.Equal(rowsBefore, rows.Count); // 4 items: 3 empty rows were consumed
        Assert.Equal("1|LENOVO ThinkPad X1 Carbon Gen 12 (PF4X9012-DEMO)|1|Laptop", rows[1]);
        Assert.Equal("2|Dell P2422H (MON-DEMO-001)|1|Monitor", rows[2]);
        Assert.Equal("3|Wireless mouse|1|Mouse", rows[3]);
        Assert.Equal("4|65W adapter|1|Power adapter", rows[4]);
        Assert.Equal("|||", rows[5]);
    }

    [Fact]
    public void FillKeepsFormattingOfRunsAroundTag()
    {
        byte[] template = BuildDocx(Para("FORM NO: ", "{{Device.", "Name}}", " (end)"));
        byte[] filled = DocxTemplateEngine.Fill(template, new Dictionary<string, string> { ["Device.Name"] = "CORP-LT-07" }, []);

        var runs = ReadDocument(filled).Descendants(W + "t").Select(t => t.Value).ToList();
        Assert.Equal(["FORM NO: ", "CORP-LT-07", "", " (end)"], runs);
    }

    [Fact]
    public void FillWithNoItemsBlanksTheTemplateRow()
    {
        byte[] template = BuildDocx(StandardBody(emptyRows: 2));
        byte[] filled = DocxTemplateEngine.Fill(template, new Dictionary<string, string>(), []);

        List<string> rows = TableRowTexts(filled);
        Assert.Equal(4, rows.Count);
        Assert.Equal("|||", rows[1]);
    }

    [Fact]
    public void ValuesAreXmlSafeAndSingleLine()
    {
        byte[] template = BuildDocx(Para("{{Notes}}"));
        byte[] filled = DocxTemplateEngine.Fill(template, new Dictionary<string, string> { ["Notes"] = "a<b>&\"c\"\r\nline2\u0001" }, []);

        Assert.Equal("a<b>&\"c\" line2", DocumentText(filled));
    }

    [Fact]
    public void UnverifiedSerialIsWrittenAsDogrulanamadiNotGuessed()
    {
        FullDeviceReport report = CreateReport(withMonitor: false);
        report.Core.SerialVerification = new SerialVerificationResult
        {
            Status = SerialVerificationStatus.Conflicting,
            Sources = [new SerialSourceReading { Source = "BIOS", CleanedValue = "AAA" }, new SerialSourceReading { Source = "CSP", CleanedValue = "BBB" }],
        };

        HandoverRecord record = HandoverRecordFactory.Create(report, new HandoverFormRequest(), Tr);

        HandoverItem device = Assert.Single(record.Items);
        Assert.Equal("Doğrulanamadı", device.SerialNumber);
        Assert.Equal("LENOVO ThinkPad X1 Carbon Gen 12 (Doğrulanamadı)", device.ItemName);
        Assert.Equal("Doğrulanamadı", HandoverRecordFactory.BuildTagValues(record, report, Tr)[HandoverTemplateTags.DeviceSerial]);
    }

    [Theory]
    [InlineData("Laptop", HandoverItemType.Laptop)]
    [InlineData("Dizüstü", HandoverItemType.Laptop)]
    [InlineData("Masaüstü", HandoverItemType.Desktop)]
    [InlineData("Workstation", HandoverItemType.Desktop)]
    [InlineData("All-in-One", HandoverItemType.AllInOne)]
    [InlineData("", HandoverItemType.Other)]
    public void ChassisTextMapsToStableCode(string deviceType, HandoverItemType expected) =>
        Assert.Equal(expected, HandoverItemBuilder.ResolveDeviceItemType(deviceType, isVirtualMachine: false));

    [Fact]
    public void MaskedReportCannotProduceHandoverForm()
    {
        FullDeviceReport report = CreateReport();
        SensitiveDataMasker.Apply(report, Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());

        Assert.Throws<InvalidOperationException>(() => HandoverRecordFactory.Create(report, Request(), En));
    }

    [Fact]
    public void ReturnFormKeepsReasonAndLinkOthersDoNot()
    {
        FullDeviceReport report = CreateReport();
        var related = Guid.NewGuid();
        HandoverFormRequest req = Request(HandoverFormType.Return);
        req.ReturnReason = HandoverReturnReason.RoleChange;
        req.RelatedRecordId = related;

        HandoverRecord ret = HandoverRecordFactory.Create(report, req, Tr);
        Assert.Equal(HandoverReturnReason.RoleChange, ret.ReturnReason);
        Assert.Equal(related, ret.RelatedRecordId);
        Assert.Equal("Görev/Departman Değişikliği", HandoverRecordFactory.BuildTagValues(ret, report, Tr)[HandoverTemplateTags.ReturnReason]);

        req.FormType = HandoverFormType.Assign;
        Assert.Equal(HandoverReturnReason.None, HandoverRecordFactory.Create(report, req, Tr).ReturnReason);
    }

    // ---------- Generator, register and CSV ----------

    [Fact]
    public void GeneratorWritesFormRecordAndAnalyticsCsv()
    {
        string dir = NewTempDir();
        try
        {
            string templatePath = Path.Combine(dir, "template.docx");
            File.WriteAllBytes(templatePath, BuildDocx(StandardBody()));
            string handoverDir = Path.Combine(dir, HandoverLedger.FolderName);

            HandoverFormResult first = HandoverFormGenerator.Generate(CreateReport(), Request(), templatePath, handoverDir, Tr);
            HandoverFormResult second = HandoverFormGenerator.Generate(CreateReport(), Request(), templatePath, handoverDir, Tr);

            Assert.EndsWith("CORP-LT-07_2026-12-21_Assign.docx", first.DocxPath, StringComparison.Ordinal);
            Assert.EndsWith("CORP-LT-07_2026-12-21_Assign_2.docx", second.DocxPath, StringComparison.Ordinal);
            Assert.True(File.Exists(first.RecordPath));
            Assert.Equal(64, first.Record.TemplateSha256.Length);
            Assert.Equal("DEMO USER", first.Record.RecipientKey);

            byte[] recordsCsv = File.ReadAllBytes(Path.Combine(handoverDir, HandoverLedger.RecordsCsvName));
            Assert.Equal([0xEF, 0xBB, 0xBF], recordsCsv.Take(3).ToArray()); // UTF-8 BOM for Excel / Power BI
            List<string[]> recordRows = ParseCsv(Encoding.UTF8.GetString(recordsCsv));
            Assert.Equal(3, recordRows.Count);
            Assert.Equal(HandoverLedger.RecordColumns, recordRows[0]);
            Assert.Equal("Assign", recordRows[1][2]);
            Assert.Equal("CORP-LT-07", recordRows[1][3]);

            List<string[]> itemRows = ParseCsv(File.ReadAllText(Path.Combine(handoverDir, HandoverLedger.ItemsCsvName)));
            Assert.Equal(1 + 8, itemRows.Count); // 2 forms x 4 lines
            Assert.Contains(itemRows, r => r[2] == "Mouse" && r[3] == "Wireless mouse" && r[9] == "Manual");
            var recordIds = recordRows.Skip(1).Select(x => x[0]).ToHashSet();
            Assert.All(itemRows.Skip(1), r => Assert.Contains(r[0], recordIds));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void CsvIsCultureIndependentAndRebuildIsIdentical()
    {
        string dir = NewTempDir();
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            HandoverRecord record = HandoverRecordFactory.Create(CreateReport(), Request(), Tr);
            record.CreatedAt = new DateTimeOffset(2026, 12, 21, 9, 5, 0, TimeSpan.FromHours(3));
            record.TemporaryUntil = new DateOnly(2027, 1, 31);
            HandoverLedger.SaveRecord(dir, record, "r1");

            string recordsPath = Path.Combine(dir, HandoverLedger.RecordsCsvName);
            string itemsPath = Path.Combine(dir, HandoverLedger.ItemsCsvName);
            string before = File.ReadAllText(recordsPath) + File.ReadAllText(itemsPath);
            string[] row = ParseCsv(File.ReadAllText(recordsPath))[1];
            Assert.Equal("2026-12-21", row[4]);
            Assert.Equal("2026-12-21T09:05:00+03:00", row[5]);
            Assert.Equal("2027-01-31", row[14]);

            File.Delete(recordsPath);
            File.Delete(itemsPath);
            HandoverLedger.Rebuild(dir);

            Assert.Equal(before, File.ReadAllText(recordsPath) + File.ReadAllText(itemsPath));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void RecordsAreImmutableAndUseStableCodes()
    {
        string dir = NewTempDir();
        try
        {
            HandoverRecord record = HandoverRecordFactory.Create(CreateReport(), Request(), Tr);
            string path = HandoverLedger.SaveRecord(dir, record, "r1");

            Assert.Throws<IOException>(() => HandoverLedger.SaveRecord(dir, record, "r1"));

            using JsonDocument json = JsonDocument.Parse(File.ReadAllText(path));
            Assert.Equal("Assign", json.RootElement.GetProperty("FormType").GetString());
            Assert.Equal("2026-12-21", json.RootElement.GetProperty("FormDate").GetString());
            Assert.Equal("Laptop", json.RootElement.GetProperty("Items")[0].GetProperty("ItemType").GetString());
            Assert.Equal(1, json.RootElement.GetProperty("SchemaVersion").GetInt32());
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void DamagedRecordFileIsSkippedNotGuessed()
    {
        string dir = NewTempDir();
        try
        {
            HandoverLedger.SaveRecord(dir, HandoverRecordFactory.Create(CreateReport(), Request(), Tr), "ok");
            File.WriteAllText(Path.Combine(dir, "broken" + HandoverLedger.RecordSuffix), "{ not json");

            var skipped = new List<string>();
            List<HandoverRecord> records = HandoverLedger.LoadRecords(dir, skipped);

            Assert.Single(records);
            Assert.Equal(["broken.handover.json"], skipped);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void FormulaLikeValuesAreNeutralizedInCsv()
    {
        HandoverRecord record = HandoverRecordFactory.Create(CreateReport(), Request(), Tr);
        record.RecipientName = "=HYPERLINK(\"http://example.invalid\")";

        string name = ParseCsv(HandoverLedger.BuildRecordsCsv([record]))[1][9];
        Assert.False(name.StartsWith('='));
    }

    [Fact]
    public void TemplateStoreKeepsOnlyValidTemplates()
    {
        string dir = NewTempDir();
        try
        {
            string good = Path.Combine(dir, "good.docx");
            string bad = Path.Combine(dir, "bad.docx");
            File.WriteAllBytes(good, BuildDocx(StandardBody()));
            File.WriteAllBytes(bad, BuildDocx(Para("{{Unknown.Tag}}")));
            string store = Path.Combine(dir, "store");

            string stored = HandoverTemplateStore.Import(good, store);
            Assert.Throws<HandoverTemplateException>(() => HandoverTemplateStore.Import(bad, store));

            Assert.Equal([stored], HandoverTemplateStore.List(store));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void DeliveryLocationIsMaskedWithOrganization()
    {
        FullDeviceReport report = CreateReport();
        report.Handover!.DeliveryLocation = "Example Holding Ltd HQ";
        SensitiveDataMasker.Apply(report, Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());

        Assert.DoesNotContain("Example Holding Ltd", report.Handover.DeliveryLocation, StringComparison.Ordinal);
    }

    // ---------- Inventory export ----------

    [Fact]
    public void SnipeItCsvUsesDocumentedColumnsAndLatestReportPerDevice()
    {
        FullDeviceReport older = CreateReport();
        older.GeneratedAt = older.GeneratedAt.AddDays(-30);
        older.Handover!.AssignedTo = "Previous User";
        FullDeviceReport newer = CreateReport();
        FullDeviceReport other = CreateReport();
        other.Core.ComputerName = "CORP-DT-03";
        other.Core.DeviceType = "Desktop";
        other.Core.SerialVerification = new SerialVerificationResult { Status = SerialVerificationStatus.Missing, Sources = [new SerialSourceReading()] };

        List<FullDeviceReport> devices = InventoryExporter.LatestPerDevice([older, newer, other]);
        string csv = InventoryExporter.BuildSnipeItCsv(devices);
        List<string[]> rows = ParseCsv(csv);

        Assert.Equal(["Asset Tag", "Name", "Serial", "Model Name", "Model Number", "Manufacturer", "Category", "Status", "Company", "Full Name", "Notes"], rows[0]);
        Assert.Equal(3, rows.Count);
        Assert.Equal(["IT-2026-0042", "CORP-DT-03", "", "ThinkPad X1 Carbon Gen 12", "21KC-DEMO", "LENOVO", "Desktop", "Ready to Deploy", "Example Holding Ltd", "Demo User"], rows[1][..10]);
        Assert.Equal("CORP-LT-07", rows[2][1]);
        Assert.Equal("PF4X9012-DEMO", rows[2][2]);
        Assert.Equal("Laptop", rows[2][6]);
        Assert.Equal("Demo User", rows[2][9]);
        Assert.DoesNotContain("Previous User", csv, StringComparison.Ordinal);
    }

    [Fact]
    public void MaskedReportExportsNoPersonOrMaskedTokens()
    {
        FullDeviceReport report = CreateReport();
        SensitiveDataMasker.Apply(report, Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());

        string csv = InventoryExporter.BuildSnipeItCsv([report]);
        string json = InventoryExporter.BuildInventoryJson([report], DateTimeOffset.Now);

        foreach (string raw in new[] { "Demo User", "Demo Technician", "CORP-LT-07", "PF4X9012-DEMO", "Example Holding Ltd", "MON-DEMO-001" })
        {
            Assert.DoesNotContain(raw, csv, StringComparison.Ordinal);
            Assert.DoesNotContain(raw, json, StringComparison.Ordinal);
        }

        Assert.DoesNotContain(SensitiveDataMasker.MaskedToken, csv, StringComparison.Ordinal);
    }

    [Fact]
    public void ExportReadsSavedReportsAndWritesBothFiles()
    {
        string dir = NewTempDir();
        try
        {
            string reports = Path.Combine(dir, "Reports", "Archive");
            Directory.CreateDirectory(reports);
            File.WriteAllText(Path.Combine(reports, "a.json"), JsonSerializer.Serialize(CreateReport(), IndentedJson));
            File.WriteAllText(Path.Combine(reports, "Reports_Index.json"), "{}");
            File.WriteAllText(Path.Combine(reports, "junk.json"), "[1,2,3]");

            InventoryExportResult result = InventoryExporter.Export(
                Path.Combine(dir, "Reports"), Path.Combine(dir, "out"), InventoryExportFormat.Both,
                now: new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero));

            Assert.Equal(1, result.DeviceCount);
            Assert.Contains("junk.json", result.Skipped);
            Assert.EndsWith("sysledger_snipeit_2026-12-21_120000.csv", result.SnipeItCsvPath, StringComparison.Ordinal);

            using JsonDocument inv = JsonDocument.Parse(File.ReadAllText(result.JsonPath));
            Assert.Equal(InventoryExporter.JsonSchemaId, inv.RootElement.GetProperty("Schema").GetString());
            JsonElement device = inv.RootElement.GetProperty("Devices")[0];
            Assert.Equal("Laptop", device.GetProperty("DeviceType").GetString());
            Assert.Equal(1, device.GetProperty("Monitors").GetArrayLength()); // internal panel excluded
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void CliParsesExportSwitchesWithWhitelist()
    {
        LaunchArguments ok = CommandLineGuard.Parse(["--export-inventory", @"C:\Reports", "--format", "SnipeIT"]);
        Assert.Equal(@"C:\Reports", ok.ExportInventorySource);
        Assert.Equal("snipeit", ok.ExportFormat);

        LaunchArguments bad = CommandLineGuard.Parse(["--format", "xml"]);
        Assert.Null(bad.ExportFormat);
        Assert.Null(bad.ExportInventorySource);
    }

    // ---------- SL-039 ----------

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("en-US")]
    public void OnePageUsesShortDiskLabelAndStaysOnePage(string lang)
    {
        var loc = new JsonLocalizer(lang);
        Assert.True(loc.Get("onepage.physicalDisks").Length < loc.Get("hw.disksTitle").Length);

        FullDeviceReport report = V094ImprovementsTests.BuildSyntheticReport(lang, "Workgroup");
        report.Mode = ReportMode.OnePageSummary;
        report.Core.StorageSummary = string.Concat(Enumerable.Repeat("NVMe SSD 1 TB / ", 10));

        string dir = NewTempDir();
        try
        {
            string pdfPath = new PdfReportGenerator(new HtmlReportGenerator()).Generate(report, loc, Path.Combine(dir, "onepage.pdf"));
            using PdfDocument pdf = PdfReader.Open(pdfPath, PdfDocumentOpenMode.Import);
            Assert.Equal(1, pdf.PageCount);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static byte[] ReplaceDocument(byte[] docx, string documentXml)
    {
        using var ms = new MemoryStream();
        ms.Write(docx);
        using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry("word/document.xml")!.Delete();
            using var w = new StreamWriter(zip.CreateEntry("word/document.xml").Open(), new UTF8Encoding(false));
            w.Write(documentXml);
        }

        return ms.ToArray();
    }
}
