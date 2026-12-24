using System.Buffers.Binary;
using System.IO.Compression;
using ITDeviceReporting.Core.Handover;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting.Handover;
using Xunit;
using static ITDeviceReporting.Tests.HandoverTestKit;

namespace ITDeviceReporting.Tests;

/// <summary>
/// Sprint-06: the built-in standard handover form, organization logo, recognition of untagged forms and the
/// template checklist. All people, organizations and devices are synthetic.
/// </summary>
public sealed class Sprint06StandardFormTests
{
    private static readonly JsonLocalizer En = new("en-US");
    private static readonly JsonLocalizer Tr = new("tr-TR");

    public static TheoryData<string, HandoverFormType> LanguagesAndTypes()
    {
        var data = new TheoryData<string, HandoverFormType>();
        foreach (string language in new[] { "tr-TR", "en-US" })
        {
            foreach (HandoverFormType type in Enum.GetValues<HandoverFormType>()) data.Add(language, type);
        }

        return data;
    }

    private static HandoverFormRequest Request(HandoverFormType type = HandoverFormType.Assign) => new()
    {
        FormType = type,
        FormDate = new DateOnly(2026, 12, 23),
        RecipientName = "Demo User",
        RecipientTitle = "Accountant",
        Department = "Finance Operations",
        Organization = "Example Holding Ltd",
        DeliveryLocation = "Head Office",
        TechnicianName = "Demo Technician",
        TechnicianTitle = "IT Support Specialist",
        TemporaryUntil = type == HandoverFormType.Temporary ? new DateOnly(2027, 1, 23) : null,
        ReturnReason = HandoverFormRules.IsReturn(type) ? HandoverReturnReason.RoleChange : HandoverReturnReason.None,
    };

    private static FullDeviceReport DetailedReport()
    {
        FullDeviceReport r = CreateReport();
        r.Core.CpuName = "Demo CPU 165U";
        r.Core.InstalledRamGb = 32;
        r.Core.RamModules = [new RamModuleInfo { MemoryType = "LPDDR5" }];
        r.Core.OsSummary = "Windows 11 Pro 25H2";
        r.Core.PhysicalDisks =
        [
            new PhysicalDiskInfo { SizeGb = 954, MediaType = "SSD", BusType = "NVMe", IsSystemDisk = true },
            new PhysicalDiskInfo { SizeGb = 58, MediaType = "Removable", BusType = "USB" },
        ];
        r.Core.Gpus = [new GpuInfo { Name = "Demo Graphics" }];
        return r;
    }

    /// <summary>PNG signature and IHDR only; enough for size checks and packaging, not a drawable picture.</summary>
    private static byte[] FakePng(int width, int height)
    {
        byte[] png = new byte[64];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(png, 0);
        png[11] = 13;
        "IHDR"u8.CopyTo(png.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20), height);
        return png;
    }

    private static string FilledText(HandoverFormType type, JsonLocalizer loc, FullDeviceReport? report = null,
        HandoverFormRequest? request = null, HandoverBranding? branding = null, string? terms = null)
    {
        string dir = NewTempDir();
        try
        {
            HandoverFormResult result = HandoverFormGenerator.GenerateStandard(report ?? DetailedReport(), request ?? Request(type), branding, terms, dir, loc);
            Assert.Equal(HandoverStandardForm.TemplateName, result.Record.TemplateName);
            return DocumentText(File.ReadAllBytes(result.DocxPath));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [MemberData(nameof(LanguagesAndTypes))]
    public void StandardFormIsValidCompleteAndFullyFilled(string language, HandoverFormType type)
    {
        var loc = new JsonLocalizer(language);
        byte[] template = HandoverStandardForm.Build(loc, new HandoverStandardFormOptions { FormType = type });
        DocxTemplateValidationResult v = DocxTemplateEngine.Validate(template, "standard.docx");
        Assert.True(v.IsValid, string.Join(", ", v.Errors));
        Assert.Empty(v.Warnings);
        Assert.True(v.HasItemsBlock);

        string text = FilledText(type, loc);
        Assert.DoesNotContain("{{", text, StringComparison.Ordinal);
        foreach (string expected in new[] { "CORP-LT-07", "PF4X9012-DEMO", "MON-DEMO-001", "Demo User", "Demo Technician", "Demo CPU 165U", "Example Holding Ltd", loc.Get($"handover.formType.{type}") })
        {
            Assert.Contains(expected, text, StringComparison.Ordinal);
        }

        Assert.NotEmpty(HandoverStandardForm.Terms(loc, type));
        Assert.All(HandoverStandardForm.Terms(loc, type), clause => Assert.Contains(clause, text, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("en-US")]
    public void StandardFormPassesItsOwnChecklist(string language)
    {
        byte[] template = HandoverStandardForm.Build(new JsonLocalizer(language));
        Assert.All(HandoverStandardCheck.Evaluate(template, "standard.docx"), c => Assert.True(c.Ok, c.Key));
    }

    [Fact]
    public void ChecklistKeysAreTranslatedAndGapsAreReported()
    {
        byte[] poor = BuildDocx(Para("FORM NO: {{Form.No}}"));
        IReadOnlyList<HandoverCheckItem> checks = HandoverStandardCheck.Evaluate(poor, "poor.docx");
        Assert.Equal(1, checks.Count(c => c.Ok));
        Assert.All(checks, c =>
        {
            Assert.NotEqual(c.Key, Tr.Get(c.Key));
            Assert.NotEqual(c.Key, En.Get(c.Key));
        });
    }

    [Fact]
    public void DeviceDetailsListInternalDiskOnlyAndUnreadValuesStayUnverified()
    {
        string text = FilledText(HandoverFormType.Assign, En);
        Assert.Contains("1 TB NVMe SSD", text, StringComparison.Ordinal);
        Assert.DoesNotContain("58 GB", text, StringComparison.Ordinal);
        Assert.Contains("32 GB LPDDR5", text, StringComparison.Ordinal);

        string unread = FilledText(HandoverFormType.Assign, Tr, CreateReport());
        Assert.Contains(Tr.Get("common.unverified"), unread, StringComparison.Ordinal);
    }

    [Fact]
    public void DeviceSectionIsLeftOutWhenTheComputerIsNotHandedOver()
    {
        HandoverFormRequest request = Request();
        request.ExcludedDetectedItems.Add(0);
        string text = FilledText(HandoverFormType.Assign, En, request: request);
        Assert.DoesNotContain(En.Get("handover.standard.section.device"), text, StringComparison.Ordinal);
        Assert.DoesNotContain("PF4X9012-DEMO", text, StringComparison.Ordinal);
        Assert.Contains("MON-DEMO-001", text, StringComparison.Ordinal);
    }

    [Fact]
    public void OwnCommitmentTextIsUsedForHandoverButNotForReturns()
    {
        const string own = "First own clause.\r\n\r\n  Second own clause {{Notes}}.  ";
        IReadOnlyList<string> terms = HandoverStandardForm.Terms(En, HandoverFormType.Assign, own);
        Assert.Equal(2, terms.Count);
        Assert.Equal("First own clause.", terms[0]);

        string text = FilledText(HandoverFormType.Assign, En, terms: own);
        Assert.Contains("First own clause.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{", text, StringComparison.Ordinal);
        Assert.Equal(HandoverStandardForm.Terms(En, HandoverFormType.Return), HandoverStandardForm.Terms(En, HandoverFormType.Return, own));
    }

    [Fact]
    public void LogoIsPackagedAndADamagedLogoIsIgnored()
    {
        var branding = new HandoverBranding { LogoPng = FakePng(600, 200) };
        Assert.Equal(["word/media/logo.png"], MediaParts(branding));
        Assert.Empty(MediaParts(new HandoverBranding { LogoPng = [1, 2, 3] }));

        static List<string> MediaParts(HandoverBranding b)
        {
            byte[] docx = HandoverStandardForm.Build(En, new HandoverStandardFormOptions { Branding = b });
            using var zip = new ZipArchive(new MemoryStream(docx), ZipArchiveMode.Read);
            return zip.Entries.Select(e => e.FullName).Where(n => n.StartsWith("word/media/", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList();
        }
    }

    [Fact]
    public void BrandingStoreSavesLoadsClearsAndRejectsOtherFiles()
    {
        string dir = NewTempDir();
        try
        {
            Assert.False(HandoverBrandingStore.Load(dir).HasLogo);
            File.WriteAllBytes(Path.Combine(dir, "logo-watermark.png"), FakePng(30, 40)); // left by an earlier build
            HandoverBrandingStore.Save(FakePng(10, 20), dir);
            Assert.Single(Directory.GetFiles(dir));
            HandoverBranding loaded = HandoverBrandingStore.Load(dir);
            Assert.True(loaded.HasLogo);
            Assert.True(HandoverBrandingStore.TryReadPngSize(loaded.LogoPng, out int w, out int h));
            Assert.Equal((10, 20), (w, h));

            Assert.Throws<InvalidDataException>(() => HandoverBrandingStore.Save([1, 2, 3], dir));
            Assert.False(HandoverBrandingStore.TryReadPngSize(FakePng(HandoverBrandingStore.MaxPixels + 1, 10), out _, out _));

            HandoverBrandingStore.Clear(dir);
            Assert.False(HandoverBrandingStore.Load(dir).HasLogo);
            Assert.Empty(Directory.GetFiles(dir));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void OrdinaryAssignmentFormIsRecognizedAndFilled()
    {
        byte[] form = BuildDocx(
            Para("EKİPMAN ZİMMET FORMU") +
            Para("TESLİM YERİ: ", "EXAMPLE CAMPUS", "      TARİH: ") +
            Para("FORM ", "NO:") +
            Table(Row("SIRA NO", "EKİPMAN ADI", "MİKTARI", "CİNSİ"), Row("1", "Old Person Laptop OLD-SERIAL", "1", "Laptop"), Row("", "", "", ""), Row("", "", "", "")) +
            Para("Teslim Edenin") + Para("Adı Soyadı: ") + Para("Unvanı:") + Para("İmzası:") +
            Para("Teslim Alanın Adı Soyadı: ") + Para("Unvanı:") + Para("İmzası:") +
            Para("BİRİM YETKİLİSİ ONAYI") + Para("Adı Soyadı:"));

        HandoverAutoTagResult result = HandoverTemplateAutoTagger.Apply(form);
        Assert.True(result.Changed);
        string text = FillTagged(result.Docx, HandoverFormType.Assign);

        Assert.Contains("EXAMPLE CAMPUS", text, StringComparison.Ordinal);
        Assert.Contains("FORM NO: CORP-LT-07", text, StringComparison.Ordinal);
        Assert.Contains("23.12.2026", text, StringComparison.Ordinal);
        Assert.Contains("Adı Soyadı: Demo Technician", text, StringComparison.Ordinal);
        Assert.Contains("Teslim Alanın Adı Soyadı: Demo User", text, StringComparison.Ordinal);
        Assert.EndsWith("Adı Soyadı:", text.TrimEnd(), StringComparison.Ordinal); // the approver signs by hand
        Assert.DoesNotContain("OLD-SERIAL", text, StringComparison.Ordinal);
        Assert.Equal(TableRowTexts(form).Count, TableRowTexts(result.Docx).Count);
    }

    [Fact]
    public void ReturnFormSwapsTheRolesOfTheParties()
    {
        byte[] form = BuildDocx(
            Para("PERSONEL ADI SOYADI:") + Para("DEPARTMANI:") + Para("İADE GEREKÇESİ:") +
            Table(Row("SIRA NO", "EKİPMAN ADI", "DURUM"), Row("", "", "")) +
            Para("Teslim Alanın") + Para("Adı Soyadı:") +
            Para("İade Edenin") + Para("Adı Soyadı:"));
        string text = FillTagged(HandoverTemplateAutoTagger.Apply(form).Docx, HandoverFormType.Return);

        Assert.Contains("PERSONEL ADI SOYADI: Demo User", text, StringComparison.Ordinal);
        Assert.Contains("DEPARTMANI: Finance Operations", text, StringComparison.Ordinal);
        Assert.Contains("Teslim Alanın\nAdı Soyadı: Demo Technician", text, StringComparison.Ordinal);
        Assert.Contains("İade Edenin\nAdı Soyadı: Demo User", text, StringComparison.Ordinal);
    }

    [Fact]
    public void EnglishFormWithLabelAndEmptyCellIsRecognized()
    {
        byte[] form = BuildDocx(
            Table(Row("Employee Name:", ""), Row("Department:", ""), Row("Date:", "")) +
            Table(Row("No", "Equipment", "Serial No", "Qty"), Row("", "", "", "")));
        HandoverAutoTagResult result = HandoverTemplateAutoTagger.Apply(form);
        List<string> rows = TableRowTexts(result.Docx);

        Assert.Equal("Employee Name:|{{Recipient.Name}}", rows[0]);
        Assert.Equal("Department:|{{Department}}", rows[1]);
        Assert.Equal("Date:|{{Form.Date}}", rows[2]);
        Assert.Contains(HandoverTemplateTags.ItemDescription, result.Tags); // serial has its own column
        Assert.Contains(HandoverTemplateTags.ItemSerial, result.Tags);
    }

    [Fact]
    public void LabelsWrappedByAWideIndentKeepTheirOwnLines()
    {
        string wrapped = Para("Teslim Alanın Adı Soyadı: Unvanı: İmzası:").Replace("<w:p>", "<w:p><w:pPr><w:ind w:left=\"142\" w:right=\"2040\"/></w:pPr>", StringComparison.Ordinal);
        byte[] docx = HandoverTemplateAutoTagger.Apply(BuildDocx(wrapped)).Docx;
        var p = ReadDocument(docx).Descendants(W + "p").First();

        Assert.Equal(3, p.Descendants(W + "br").Count());
        Assert.Null(p.Descendants(W + "ind").Single().Attribute(W + "right"));
        Assert.Contains("Adı Soyadı: {{Recipient.Name}}", DocumentText(docx), StringComparison.Ordinal);
        Assert.Contains("Unvanı: {{Recipient.Title}}", DocumentText(docx), StringComparison.Ordinal);
        Assert.True(DocxTemplateEngine.Validate(docx, "x.docx").IsValid);
    }

    [Fact]
    public void DocumentWithoutKnownLabelsIsReturnedUnchanged()
    {
        byte[] letter = BuildDocx(Para("Dear team,") + Para("the meeting starts at ten."));
        HandoverAutoTagResult result = HandoverTemplateAutoTagger.Apply(letter);
        Assert.False(result.Changed);
        Assert.Same(letter, result.Docx);
    }

    [Fact]
    public void RecognizedTemplateIsStoredWithoutTouchingTheOriginal()
    {
        string dir = NewTempDir();
        try
        {
            byte[] tagged = HandoverTemplateAutoTagger.Apply(BuildDocx(Para("FORM NO:"))).Docx;
            string first = HandoverTemplateStore.ImportBytes(tagged, "form.docx", dir);
            string second = HandoverTemplateStore.ImportBytes(tagged, "form.docx", dir);
            Assert.NotEqual(first, second);
            Assert.Equal(tagged, File.ReadAllBytes(second));
            Assert.Throws<HandoverTemplateException>(() => HandoverTemplateStore.ImportBytes([1, 2, 3], "bad.docx", dir));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static string FillTagged(byte[] template, HandoverFormType type)
    {
        HandoverRecord record = HandoverRecordFactory.Create(CreateReport(), Request(type), Tr);
        byte[] filled = DocxTemplateEngine.Fill(template, HandoverRecordFactory.BuildTagValues(record, CreateReport(), Tr), HandoverRecordFactory.BuildItemRows(record, Tr));
        string text = DocumentText(filled);
        Assert.DoesNotContain("{{", text, StringComparison.Ordinal);
        return text;
    }
}
