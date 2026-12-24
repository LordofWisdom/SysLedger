using System.IO.Compression;
using System.Text;
using ITDeviceReporting.Core.Handover;
using ITDeviceReporting.Core.Inventory;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting.Handover;
using ITDeviceReporting.Security;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>
/// Sprint-07 review findings. Each test failed on the code before the fix. All values are synthetic.
/// </summary>
public sealed class Sprint07HardeningTests : IDisposable
{
    private static readonly byte[] Key = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
    private readonly string _dir = HandoverTestKit.NewTempDir();
    private readonly JsonLocalizer _loc = new("en-US");

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    // ---- File names -------------------------------------------------------------------------------------------

    [Fact]
    public void SafeCombineLongNameKeepsTheExtension()
    {
        string path = PathSecurity.SafeCombine(_dir, new string('a', 300) + ".html");
        Assert.Equal(".html", Path.GetExtension(path));
        Assert.True(Path.GetFileName(path).Length <= 200);
    }

    [Theory]
    [InlineData("CON.tar.gz")]
    [InlineData("com\u00B9")]
    [InlineData("CONOUT$")]
    public void SanitizeFileSegmentEveryReservedDeviceNameIsPrefixed(string name) =>
        Assert.StartsWith("_", PathSecurity.SanitizeFileSegment(name), StringComparison.Ordinal);

    [Fact]
    public void SanitizeFileSegmentShortenedNeverEndsWithDotSpaceOrHalfCharacter()
    {
        Assert.Equal(new string('a', 79), PathSecurity.SanitizeFileSegment(new string('a', 79) + ". rest"));
        Assert.Equal(new string('a', 79), PathSecurity.SanitizeFileSegment(new string('a', 79) + "\U0001F4BB rest"));
    }

    [Fact]
    public async Task RenameReportLongNameThatAlreadyExistsFinishesAndKeepsBothReports()
    {
        string root = Path.Combine(_dir, "archive");
        var service = new ReportArchiveService();
        AddReport(service, root, "r1", "first");
        AddReport(service, root, "r2", "second");
        string longName = new('n', 90);

        Task work = Task.Run(() =>
        {
            Assert.NotNull(service.RenameReport(root, "r1", longName));
            Assert.NotNull(service.RenameReport(root, "r2", longName));
        });
        Assert.Same(work, await Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(15))));
        await work;

        List<ReportArchiveEntry> entries = service.LoadIndex(root).Reports;
        Assert.Equal(2, entries.Count);
        Assert.All(entries, e => Assert.True(File.Exists(e.HtmlPath)));
        Assert.NotEqual(entries[0].HtmlPath, entries[1].HtmlPath);
    }

    [Fact]
    public void ImportTemplateLongFileNameStaysInTheTemplateList()
    {
        byte[] docx = HandoverTestKit.BuildDocx(HandoverTestKit.StandardBody());
        string stored = HandoverTemplateStore.ImportBytes(docx, new string('t', 120) + ".docx", _dir);
        Assert.Contains(stored, HandoverTemplateStore.List(_dir));
    }

    // ---- Report archive ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData("{ \"Reports\": [ {")]
    [InlineData("")]
    [InlineData("{ \"Reports\": null }")]
    public void DamagedIndexIsRebuiltFromReportFilesAndKeptAsCopy(string damaged)
    {
        string root = Path.Combine(_dir, "archive");
        var service = new ReportArchiveService();
        AddReport(service, root, "r1", "first");
        AddReport(service, root, "r2", "second");
        File.WriteAllText(ReportArchiveService.GetIndexPath(root), damaged);

        Assert.Equal(["r1", "r2"], service.LoadIndex(root).Reports.Select(r => r.Id).Order());

        AddReport(service, root, "r3", "third");
        List<ReportArchiveEntry> entries = service.LoadIndex(root).Reports;
        Assert.Equal(["r1", "r2", "r3"], entries.Select(r => r.Id).Order());
        Assert.All(entries, e => Assert.True(File.Exists(e.HtmlPath)));
        Assert.Single(Directory.GetFiles(root, "Reports_Index.damaged-*.json"));
    }

    [Fact]
    public void IndexThatCannotBeReadIsNeverOverwritten()
    {
        string root = Path.Combine(_dir, "archive");
        var service = new ReportArchiveService();
        AddReport(service, root, "r1", "first");
        string index = ReportArchiveService.GetIndexPath(root);
        string before = File.ReadAllText(index);

        using (new FileStream(index, FileMode.Open, FileAccess.Read, FileShare.Delete))
        {
            Assert.ThrowsAny<IOException>(() => AddReport(service, root, "r2", "second"));
        }

        Assert.Equal(before, File.ReadAllText(index));
    }

    [Fact]
    public void DeleteReportFileInUseStaysListedAndIsReported()
    {
        string root = Path.Combine(_dir, "archive");
        var service = new ReportArchiveService();
        ReportArchiveEntry locked = AddReport(service, root, "r1", "first");
        AddReport(service, root, "r2", "second");

        using (new FileStream(locked.HtmlPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False(service.DeleteReport(root, "r1"));
            (int deleted, int notFound, int inUse) = service.DeleteReports(root, ["r1", "r2", "missing"]);
            Assert.Equal((1, 1, 1), (deleted, notFound, inUse));
            Assert.Equal("r1", Assert.Single(service.LoadIndex(root).Reports).Id);
        }

        Assert.True(service.DeleteReport(root, "r1"));
        Assert.False(File.Exists(locked.HtmlPath));
    }

    // ---- Handover register ------------------------------------------------------------------------------------

    [Fact]
    public void CreateFormRegisterCsvOpenInExcelKeepsFormAndRecordOnce()
    {
        FullDeviceReport report = HandoverTestKit.CreateReport();
        var request = new HandoverFormRequest { RecipientName = "Demo User" };
        HandoverFormGenerator.GenerateStandard(report, request, null, null, _dir, _loc);

        HandoverFormResult second;
        using (new FileStream(Path.Combine(_dir, HandoverLedger.RecordsCsvName), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            second = HandoverFormGenerator.GenerateStandard(report, request, null, null, _dir, _loc);
        }

        Assert.False(second.RegisterUpdated);
        Assert.True(File.Exists(second.DocxPath));
        Assert.Equal(2, HandoverLedger.LoadRecords(_dir).Count);

        HandoverFormResult third = HandoverFormGenerator.GenerateStandard(report, request, null, null, _dir, _loc);
        Assert.True(third.RegisterUpdated);
        Assert.Equal(4, HandoverTestKit.ParseCsv(File.ReadAllText(Path.Combine(_dir, HandoverLedger.RecordsCsvName))).Count);
    }

    [Fact]
    public void RecordWithoutItemListIsSkippedAndDoesNotBlockNewForms()
    {
        File.WriteAllText(Path.Combine(_dir, "broken" + HandoverLedger.RecordSuffix),
            $"{{ \"RecordId\": \"{Guid.NewGuid()}\", \"Items\": null }}");
        var skipped = new List<string>();
        HandoverLedger.Rebuild(_dir, skipped);
        Assert.Equal(["broken" + HandoverLedger.RecordSuffix], skipped);
    }

    // ---- Inventory export -------------------------------------------------------------------------------------

    [Fact]
    public void InventoryExportOneDamagedReportDoesNotStopTheOthers()
    {
        string source = Path.Combine(_dir, "in");
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "bad.json"), "{ \"report\": { \"computerName\": \"CORP-LT-09\", \"core\": null } }");
        new ITDeviceReporting.Reporting.JsonReportGenerator().Generate(HandoverTestKit.CreateReport(), _loc, Path.Combine(source, "good.json"));

        InventoryExportResult result = InventoryExporter.Export(source, Path.Combine(_dir, "out"), InventoryExportFormat.Both);
        Assert.Equal(1, result.DeviceCount);
        Assert.Equal(["bad.json"], result.Skipped);
    }

    // ---- Masking ----------------------------------------------------------------------------------------------

    [Fact]
    public void MaskingCoversSpacedIdentifiersPeopleAndDeviceNames()
    {
        FullDeviceReport r = HandoverTestKit.CreateReport();
        r.Core.SerialNumber = "PF 4X90 DEMO";
        r.Core.PhysicalDisks.Add(new PhysicalDiskInfo { SerialNumber = "0025 38B1 DEMO" });
        r.Core.LogicalDisks.Add(new LogicalDiskInfo { VolumeName = "Demo User backup" });
        r.Core.NetworkAdapters.Add(new NetworkAdapterInfo { Name = "Example Holding Ltd VPN", Description = "Tunnel" });
        r.Handover!.AssetTag = "IT 2026 0042";
        r.Handover.Notes = "Handed to Demo User by Demo Technician, tag IT 2026 0042";
        PeripheralInventoryData p = r.Peripherals!;
        p.Monitors[1].DeviceId = @"DISPLAY\DEL1234\5&1a2b3c4d&0&UID4352";
        p.OtherPeripherals.Add(new PeripheralDevice { Model = @"\\PRINTSRV-DEMO\Finance", DeviceId = "IP_10.20.30.40", ConnectionType = @"\\PRINTSRV-DEMO\Finance" });
        p.DisconnectedRegistered.Add(new PeripheralDevice { Model = "Demo's Earbuds", DeviceId = @"BTHENUM\DEV_00AABBCCDDEE\7&DEMO&0&BLUETOOTHDEVICE_00AABBCCDDEE" });

        SensitiveDataMasker.Apply(r, Key);
        string all = System.Text.Json.JsonSerializer.Serialize(r);

        foreach (string secret in new[]
                 {
                     "4X90", "38B1", "2026 0042", "Demo User", "Demo Technician", "Example Holding", "1a2b3c4d", "PRINTSRV", "20.30",
                     "00AABBCCDDEE", "Demo\\u0027s", "Earbuds",
                 })
        {
            Assert.DoesNotContain(secret, all, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void MaskingKeepsStatusTextsReadable()
    {
        Assert.Equal("Not provided by device", SensitiveDataMasker.MaskIdentifierIfReal("Not provided by device"));
        Assert.Equal("Cihaz tarafından sağlanmadı", SensitiveDataMasker.MaskIdentifierIfReal("Cihaz tarafından sağlanmadı"));
    }

    // ---- Word templates ---------------------------------------------------------------------------------------

    private const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    [Fact]
    public void TemplateWithLinkedOutsideContentIsRejected()
    {
        byte[] docx = AddParts(("word/_rels/document.xml.rels", Rels("image", "https://example.invalid/pixel.png")));
        Assert.Contains("ExternalContent", DocxTemplateEngine.Validate(docx, "form.docx").Errors);
    }

    [Fact]
    public void TemplateWithHyperlinkIsStillAccepted()
    {
        byte[] docx = AddParts(("word/_rels/document.xml.rels", Rels("hyperlink", "https://example.invalid/policy")));
        Assert.True(DocxTemplateEngine.Validate(docx, "form.docx").IsValid);
    }

    [Theory]
    [InlineData("word/activeX/activeX1.xml")]
    [InlineData("word/embeddings/oleObject1.bin")]
    public void TemplateWithActiveContentIsRejected(string part) =>
        Assert.Contains("ActiveContent", DocxTemplateEngine.Validate(AddParts((part, "<x/>")), "form.docx").Errors);

    [Fact]
    public void FormFromTemplateLinkedToAnotherTemplateHasNoOutsideLink()
    {
        byte[] docx = AddParts(
            ("word/_rels/settings.xml.rels", Rels("attachedTemplate", "https://example.invalid/base.dotx")),
            ("word/settings.xml", $"<w:settings xmlns:w=\"{HandoverTestKit.W}\" xmlns:r=\"{RelNs}\"><w:zoom w:percent=\"100\"/><w:attachedTemplate r:id=\"rId1\"/></w:settings>"));
        Assert.True(DocxTemplateEngine.Validate(docx, "form.docx").IsValid);

        byte[] filled = DocxTemplateEngine.Fill(docx, new Dictionary<string, string>(), []);
        using var zip = new ZipArchive(new MemoryStream(filled), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry e in zip.Entries)
        {
            using var reader = new StreamReader(e.Open());
            string text = reader.ReadToEnd();
            Assert.DoesNotContain("example.invalid", text, StringComparison.Ordinal);
            Assert.DoesNotContain("attachedTemplate", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TemplateWithExtremeNestingIsRejectedInsteadOfCrashing()
    {
        string body = string.Concat(Enumerable.Repeat("<w:sdt>", 5000)) + string.Concat(Enumerable.Repeat("</w:sdt>", 5000));
        Assert.Contains("NotDocx", DocxTemplateEngine.Validate(HandoverTestKit.BuildDocx(body), "form.docx").Errors);
    }

    // ---- Windows libraries ------------------------------------------------------------------------------------

    [Fact]
    public void EveryProjectWithNativeCallsLoadsWindowsLibrariesOnlyFromSystem32()
    {
        string src = Path.Combine(FindRepoRoot(), "src");
        foreach (string project in Directory.GetDirectories(src))
        {
            string code = string.Concat(Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                .Select(File.ReadAllText));
            if (!code.Contains("[DllImport(", StringComparison.Ordinal)) continue;
            Assert.Contains("[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]", code, StringComparison.Ordinal);
            Assert.DoesNotContain("FileName = \"explorer.exe\"", code, StringComparison.Ordinal);
        }
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------

    private ReportArchiveEntry AddReport(ReportArchiveService service, string root, string id, string baseName)
    {
        ReportArchiveService.EnsureStructure(root);
        FullDeviceReport report = HandoverTestKit.CreateReport();
        report.Files = new ReportOutputFiles
        {
            ReportId = id,
            BaseFileName = baseName,
            OutputDirectory = root,
            HtmlPath = Path.Combine(ReportArchiveService.GetHtmlDirectory(root), baseName + ".html"),
            CsvPath = Path.Combine(ReportArchiveService.GetArchiveDirectory(root), baseName + ".csv"),
            JsonPath = Path.Combine(ReportArchiveService.GetArchiveDirectory(root), baseName + ".json"),
        };
        File.WriteAllText(report.Files.HtmlPath, "<html></html>");
        File.WriteAllText(report.Files.CsvPath, "a");
        new ITDeviceReporting.Reporting.JsonReportGenerator().Generate(report, _loc, report.Files.JsonPath);
        return service.RegisterReport(root, report);
    }

    private static string Rels(string type, string target) =>
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
        $"<Relationship Id=\"rId1\" Type=\"{RelNs}/{type}\" Target=\"{target}\" TargetMode=\"External\"/></Relationships>";

    private static byte[] AddParts(params (string Name, string Content)[] parts)
    {
        using var ms = new MemoryStream();
        ms.Write(HandoverTestKit.BuildDocx(HandoverTestKit.StandardBody()));
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach ((string name, string content) in parts)
            {
                using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                w.Write(content);
            }
        }

        return ms.ToArray();
    }

    private static string FindRepoRoot()
    {
        DirectoryInfo? d = new(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "SysLedger.sln"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
