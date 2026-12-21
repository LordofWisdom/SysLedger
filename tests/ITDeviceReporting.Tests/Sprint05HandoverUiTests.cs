using ITDeviceReporting.Core.Handover;
using ITDeviceReporting.Core.Inventory;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting.Handover;
using Xunit;
using static ITDeviceReporting.Tests.HandoverTestKit;

namespace ITDeviceReporting.Tests;

/// <summary>
/// Sprint-05: rules behind the handover form screen (SL-041b), the starter template and inventory export of
/// selected reports. All people, organizations and devices are synthetic.
/// </summary>
public sealed class Sprint05HandoverUiTests
{
    private static readonly JsonLocalizer En = new("en-US");
    private static readonly JsonLocalizer Tr = new("tr-TR");
    private static readonly DateOnly Day = new(2026, 12, 21);

    private static HandoverFormRequest ValidRequest(HandoverFormType type = HandoverFormType.Assign) => new()
    {
        FormType = type,
        FormDate = Day,
        RecipientName = "Demo User",
        TemporaryUntil = type == HandoverFormType.Temporary ? Day.AddDays(14) : null,
        ReturnReason = HandoverFormRules.IsReturn(type) ? HandoverReturnReason.RoleChange : HandoverReturnReason.None,
    };

    private static HandoverRecord Record(HandoverFormType type, string formNo, int day, Guid? related = null) => new()
    {
        FormType = type,
        FormNo = formNo,
        FormDate = new DateOnly(2026, 12, day),
        CreatedAt = new DateTimeOffset(2026, 12, day, 9, 0, 0, TimeSpan.Zero),
        RecipientName = "Demo User",
        RelatedRecordId = related,
    };

    [Fact]
    public void BlockReasonRefusesMaskedAndMissingJson()
    {
        FullDeviceReport report = CreateReport();
        Assert.Null(HandoverFormRules.BlockReason(report, hasJson: true));
        Assert.Equal(HandoverFormRules.MissingJsonKey, HandoverFormRules.BlockReason(report, hasJson: false));
        Assert.Equal(HandoverFormRules.MissingJsonKey, HandoverFormRules.BlockReason(null, hasJson: true));

        report.IsMasked = true;
        Assert.Equal(HandoverFormRules.MaskedReportKey, HandoverFormRules.BlockReason(report, hasJson: true));
    }

    [Fact]
    public void DefaultsPreferReportValuesAndNeverRememberRecipient()
    {
        FullDeviceReport report = CreateReport();
        report.Handover!.TechnicianName = string.Empty;
        report.Handover.OrganizationName = string.Empty;

        HandoverFormRequest d = HandoverFormRules.CreateDefaults(report, "Demo Technician", "IT Specialist", "Example Holding Ltd", "Head Office", Day);

        Assert.Equal(Day, d.FormDate);
        Assert.Equal("Demo User", d.RecipientName);                 // from the report
        Assert.Equal("Finance Operations", d.Department);           // from the report
        Assert.Equal("Demo Technician", d.TechnicianName);          // report empty -> remembered
        Assert.Equal("Example Holding Ltd", d.Organization);        // report empty -> remembered
        Assert.Equal("Head Office", d.DeliveryLocation);

        report.Handover.DeliveryLocation = "Branch Office";
        Assert.Equal("Branch Office", HandoverFormRules.CreateDefaults(report, rememberedDeliveryLocation: "Head Office").DeliveryLocation);
    }

    [Theory]
    [InlineData(HandoverFormType.Assign)]
    [InlineData(HandoverFormType.Temporary)]
    [InlineData(HandoverFormType.Return)]
    [InlineData(HandoverFormType.TemporaryReturn)]
    public void ValidateAcceptsCompleteRequests(HandoverFormType type)
    {
        Assert.Empty(HandoverFormRules.Validate(ValidRequest(type), hasTemplate: true, detectedItemCount: 2));
    }

    [Fact]
    public void ValidateReportsEveryMissingPiece()
    {
        var request = new HandoverFormRequest { FormType = HandoverFormType.Temporary, FormDate = Day, RecipientName = " " };
        request.ExcludedDetectedItems.UnionWith([0, 1]);

        List<string> errors = HandoverFormRules.Validate(request, hasTemplate: false, detectedItemCount: 2);

        Assert.Contains(HandoverFormRules.TemplateRequiredKey, errors);
        Assert.Contains(HandoverFormRules.RecipientRequiredKey, errors);
        Assert.Contains(HandoverFormRules.TemporaryUntilRequiredKey, errors);
        Assert.Contains(HandoverFormRules.NoItemsKey, errors);

        request.TemporaryUntil = Day.AddDays(-1);
        Assert.Contains(HandoverFormRules.TemporaryUntilBeforeDateKey, HandoverFormRules.Validate(request, true, 2));

        var ret = new HandoverFormRequest { FormType = HandoverFormType.Return, FormDate = Day, RecipientName = "Demo User" };
        Assert.Equal([HandoverFormRules.ReturnReasonRequiredKey], HandoverFormRules.Validate(ret, true, 1));
    }

    [Fact]
    public void ValidateManualItemAloneIsEnough()
    {
        HandoverFormRequest request = ValidRequest();
        request.IncludeDetectedItems = false;
        Assert.Contains(HandoverFormRules.NoItemsKey, HandoverFormRules.Validate(request, true, 2));

        request.ManualItems.Add(new HandoverItem { ItemType = HandoverItemType.Mouse, ItemName = "Wireless mouse" });
        Assert.Empty(HandoverFormRules.Validate(request, true, 2));
    }

    [Fact]
    public void ReturnCandidatesListOpenHandoversOfTheSameDeviceNewestFirst()
    {
        HandoverRecord oldAssign = Record(HandoverFormType.Assign, "CORP-LT-07", 1);
        HandoverRecord returned = Record(HandoverFormType.Return, "CORP-LT-07", 5, related: oldAssign.RecordId);
        HandoverRecord newAssign = Record(HandoverFormType.Assign, "CORP-LT-07", 10);
        HandoverRecord temporary = Record(HandoverFormType.Temporary, "corp-lt-07", 12);
        HandoverRecord otherDevice = Record(HandoverFormType.Assign, "CORP-DT-03", 15);
        HandoverRecord condition = Record(HandoverFormType.ConditionReport, "CORP-LT-07", 16);
        HandoverRecord[] all = [oldAssign, returned, newAssign, temporary, otherDevice, condition];

        List<HandoverRecord> forReturn = HandoverFormRules.ReturnCandidates(all, "CORP-LT-07", HandoverFormType.Return);
        Assert.Equal([temporary.RecordId, newAssign.RecordId], forReturn.Select(r => r.RecordId));

        List<HandoverRecord> forTemporaryReturn = HandoverFormRules.ReturnCandidates(all, "CORP-LT-07", HandoverFormType.TemporaryReturn);
        Assert.Equal([temporary.RecordId], forTemporaryReturn.Select(r => r.RecordId));
    }

    [Fact]
    public void FactoryLeavesOutExcludedDetectedItemsAndKeepsTheirCondition()
    {
        FullDeviceReport report = CreateReport(withMonitor: true);
        HandoverFormRequest request = ValidRequest();
        request.DetectedItemConditions[0] = HandoverItemCondition.Damaged;
        request.ExcludedDetectedItems.Add(1); // external monitor
        request.ManualItems.Add(new HandoverItem { ItemType = HandoverItemType.Charger, ItemName = "65W adapter" });

        HandoverRecord record = HandoverRecordFactory.Create(report, request, En);

        Assert.Equal(2, record.Items.Count);
        Assert.Equal(HandoverItemSource.Detected, record.Items[0].Source);
        Assert.Equal(HandoverItemCondition.Damaged, record.Items[0].Condition);
        Assert.Equal("65W adapter", record.Items[1].ItemName);
        Assert.Equal([1, 2], record.Items.Select(i => i.LineNo));
        Assert.DoesNotContain(record.Items, i => i.SerialNumber == "MON-DEMO-001");
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("tr-TR")]
    public void SampleTemplateIsValidAndUsesEveryTag(string language)
    {
        var loc = new JsonLocalizer(language);
        DocxTemplateValidationResult result = DocxTemplateEngine.Validate(HandoverSampleTemplate.Build(loc), "sample.docx");

        Assert.True(result.IsValid, string.Join(", ", result.Errors));
        Assert.Empty(result.Warnings);
        Assert.True(result.HasItemsBlock);
        foreach (string tag in HandoverTemplateTags.Fields.Concat(HandoverTemplateTags.ItemFields)
                     .Except([HandoverTemplateTags.ItemManufacturer, HandoverTemplateTags.ItemModel, HandoverTemplateTags.ItemAssetTag, HandoverTemplateTags.ItemConditionNote]))
        {
            Assert.Contains(tag, result.FoundTags);
        }
    }

    [Fact]
    public void SampleTemplateSavesUniqueFilesAndProducesAFilledForm()
    {
        string dir = NewTempDir();
        try
        {
            string first = HandoverSampleTemplate.Save(dir, Tr);
            string second = HandoverSampleTemplate.Save(dir, Tr);
            Assert.NotEqual(first, second);
            Assert.True(File.Exists(first) && File.Exists(second));

            string handoverDir = Path.Combine(dir, "Handover");
            HandoverFormResult result = HandoverFormGenerator.Generate(CreateReport(), ValidRequest(), first, handoverDir, Tr);

            byte[] docx = File.ReadAllBytes(result.DocxPath);
            string text = DocumentText(docx);
            Assert.DoesNotContain("{{", text, StringComparison.Ordinal);
            Assert.Contains("CORP-LT-07", text, StringComparison.Ordinal);
            Assert.Contains("PF4X9012-DEMO", text, StringComparison.Ordinal);
            Assert.Contains("MON-DEMO-001", text, StringComparison.Ordinal);
            Assert.Contains("Demo User", text, StringComparison.Ordinal);

            byte[] template = File.ReadAllBytes(first);
            Assert.Equal(TableRowTexts(template).Count, TableRowTexts(docx).Count);
            Assert.True(File.Exists(Path.Combine(handoverDir, HandoverLedger.RecordsCsvName)));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void InventoryExportOfSelectedReportsKeepsNewestPerDevice()
    {
        FullDeviceReport older = CreateReport();
        older.GeneratedAt = older.GeneratedAt.AddDays(-3);
        older.Core.Model = "Old Model";
        FullDeviceReport newer = CreateReport();
        FullDeviceReport other = CreateReport();
        other.ComputerName = other.Core.ComputerName = "CORP-DT-03";
        other.Core.SerialNumber = other.Core.SerialVerification!.ResolvedSerial = "DT03-DEMO";

        string dir = NewTempDir();
        try
        {
            InventoryExportResult result = InventoryExporter.Export(
                [older, newer, other], dir, InventoryExportFormat.Both, now: new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero));

            Assert.Equal(3, result.ReportsRead);
            Assert.Equal(2, result.DeviceCount);
            Assert.True(File.Exists(result.SnipeItCsvPath));
            Assert.True(File.Exists(result.JsonPath));
            string csv = File.ReadAllText(result.SnipeItCsvPath);
            Assert.DoesNotContain("Old Model", csv, StringComparison.Ordinal);
            Assert.Contains("DT03-DEMO", csv, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData("Dell", "Dell U2723QE", "Dell U2723QE (SN-1)")]
    [InlineData("Dell", "P2422H", "Dell P2422H (SN-1)")]
    [InlineData("LENOVO", "Lenovo ThinkVision T24", "Lenovo ThinkVision T24 (SN-1)")]
    [InlineData("", "", "Unverified (SN-1)")]
    public void ComposeNameDoesNotRepeatTheMaker(string maker, string model, string expected)
    {
        Assert.Equal(expected, HandoverItemBuilder.ComposeName(maker, model, "SN-1", "Unverified"));
    }

    [Fact]
    public void ValidationCodesHaveLocalizedMessages()
    {
        string[] codes =
        [
            "NotFound", "TooLarge", "TooManyEntries", "MacroEnabled", "NotDocx", "MissingDocument", "UnknownTag",
            "ItemTagOutsideBlock", "ItemsBlockOutsideTable", "ItemsBlockNotClosedInRow", "NoTags", "NoItemsBlock",
        ];
        foreach (JsonLocalizer loc in new[] { En, Tr })
        {
            foreach (string code in codes)
            {
                string key = "handover.validation." + code;
                Assert.NotEqual(key, loc.Get(key));
            }

            Assert.Contains("{{#Items}}", loc.Format("handover.validation.ItemTagOutsideBlock", "Item.Name"), StringComparison.Ordinal);
        }
    }
}
