using System.Globalization;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.Core.Handover;

/// <summary>
/// Builds a handover record from a device report plus the technician's input, and the tag values used to fill
/// a .docx template. Masked reports are refused: a handover form exists to identify the person and the device.
/// </summary>
public static class HandoverRecordFactory
{
    public static HandoverRecord Create(FullDeviceReport report, HandoverFormRequest request, ILocalizer loc)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(loc);

        if (report.IsMasked)
        {
            throw new InvalidOperationException("Handover forms cannot be created from a masked report.");
        }

        CorporateHandoverMetadata h = report.Handover ?? new CorporateHandoverMetadata();
        string recipient = Pick(request.RecipientName, h.AssignedTo);

        var record = new HandoverRecord
        {
            FormType = request.FormType,
            FormNo = Pick(report.Core.ComputerName, report.ComputerName),
            FormDate = request.FormDate,
            CreatedAt = DateTimeOffset.Now,
            Organization = Given(request.Organization, h.OrganizationName),
            DeliveryLocation = Given(request.DeliveryLocation, h.DeliveryLocation),
            Department = Given(request.Department, h.Department),
            RecipientName = recipient,
            RecipientKey = HandoverRecord.NormalizeKey(recipient),
            RecipientTitle = Given(request.RecipientTitle, h.RecipientTitle),
            TechnicianName = Given(request.TechnicianName, h.TechnicianName),
            TechnicianTitle = Given(request.TechnicianTitle, h.TechnicianTitle),
            TemporaryUntil = request.FormType is HandoverFormType.Temporary ? request.TemporaryUntil : null,
            ReturnReason = request.FormType is HandoverFormType.Return or HandoverFormType.TemporaryReturn
                ? request.ReturnReason
                : HandoverReturnReason.None,
            RelatedRecordId = request.RelatedRecordId,
            Supersedes = request.Supersedes,
            ReportId = report.Files.ReportId,
        };

        if (request.IncludeDetectedItems)
        {
            List<HandoverItem> detected = HandoverItemBuilder.BuildDetectedItems(report, loc, request.ConnectedPeripherals);
            if (request.AssetTag is not null) detected[0].AssetTag = request.AssetTag.Trim();
            for (int i = 0; i < detected.Count; i++)
            {
                if (request.ExcludedDetectedItems.Contains(i)) continue;
                if (request.DetectedItemConditions.TryGetValue(i, out HandoverItemCondition condition))
                {
                    detected[i].Condition = condition;
                }

                record.Items.Add(detected[i]);
            }
        }

        foreach (HandoverItem manual in request.ManualItems)
        {
            if (string.IsNullOrWhiteSpace(manual.ItemName)) continue;
            manual.Source = HandoverItemSource.Manual;
            manual.ItemName = manual.ItemName.Trim();
            manual.Quantity = Math.Max(1, manual.Quantity);
            record.Items.Add(manual);
        }

        for (int i = 0; i < record.Items.Count; i++)
        {
            record.Items[i].LineNo = i + 1;
        }

        return record;
    }

    /// <summary>Values for single tags such as {{Device.Name}}.</summary>
    public static Dictionary<string, string> BuildTagValues(HandoverRecord record, FullDeviceReport report, ILocalizer loc)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(loc);

        CultureInfo culture = CultureInfo.GetCultureInfo(loc.LanguageCode);
        string unverified = loc.Get("common.unverified");
        HandoverItem? device = record.Items.FirstOrDefault(HandoverItemBuilder.IsComputer);
        string serial = HandoverItemBuilder.ResolveSystemSerial(report.Core);

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [HandoverTemplateTags.FormNo] = record.FormNo,
            [HandoverTemplateTags.FormDate] = record.FormDate.ToString("d", culture),
            [HandoverTemplateTags.FormType] = loc.Get($"handover.formType.{record.FormType}"),
            [HandoverTemplateTags.FormReference] = FormReference(record),
            [HandoverTemplateTags.DeviceName] = record.FormNo,
            [HandoverTemplateTags.DeviceType] = device is null
                ? loc.Get($"handover.itemType.{HandoverItemBuilder.ResolveDeviceItemType(report.Core.DeviceType, report.Core.IsVirtualMachine)}")
                : TypeText(device, loc),
            [HandoverTemplateTags.DeviceManufacturer] = Or(report.Core.Manufacturer, unverified),
            [HandoverTemplateTags.DeviceModel] = Or(report.Core.Model, unverified),
            [HandoverTemplateTags.DeviceSerial] = serial.Length > 0 ? serial : unverified,
            [HandoverTemplateTags.DeviceDescription] = HandoverItemBuilder.ComposeDescription(
                HardwareValueValidator.CleanOrEmpty(report.Core.Manufacturer), HardwareValueValidator.CleanOrEmpty(report.Core.Model), unverified),
            [HandoverTemplateTags.DeviceOs] = OrText(HandoverSpecText.OperatingSystem(report.Core.OsSummary), unverified),
            [HandoverTemplateTags.DeviceCpu] = OrText(HandoverSpecText.Processor(report.Core.CpuName), unverified),
            [HandoverTemplateTags.DeviceRam] = OrText(HandoverSpecText.Memory(report.Core, culture), unverified),
            [HandoverTemplateTags.DeviceStorage] = OrText(HandoverSpecText.Storage(report.Core, culture), unverified),
            [HandoverTemplateTags.DeviceGpu] = GpuText(report.Core, unverified),
            [HandoverTemplateTags.AssetTag] = device?.AssetTag ?? string.Empty,
            [HandoverTemplateTags.ItemsCount] = record.Items.Count.ToString(CultureInfo.InvariantCulture),
            [HandoverTemplateTags.ReportDate] = report.GeneratedAt.ToString("d", culture),
            [HandoverTemplateTags.ReportId] = record.ReportId,
            [HandoverTemplateTags.Organization] = record.Organization,
            [HandoverTemplateTags.DeliveryLocation] = record.DeliveryLocation,
            [HandoverTemplateTags.Department] = record.Department,
            [HandoverTemplateTags.RecipientName] = record.RecipientName,
            [HandoverTemplateTags.RecipientTitle] = record.RecipientTitle,
            [HandoverTemplateTags.TechnicianName] = record.TechnicianName,
            [HandoverTemplateTags.TechnicianTitle] = record.TechnicianTitle,
            [HandoverTemplateTags.TemporaryUntil] = record.TemporaryUntil?.ToString("d", culture) ?? string.Empty,
            [HandoverTemplateTags.ReturnReason] = record.ReturnReason == HandoverReturnReason.None
                ? string.Empty
                : loc.Get($"handover.returnReason.{record.ReturnReason}"),
            [HandoverTemplateTags.Notes] = report.Handover?.Notes ?? string.Empty,
        };
    }

    /// <summary>Values for each repeated equipment row inside {{#Items}} … {{/Items}}.</summary>
    public static List<Dictionary<string, string>> BuildItemRows(HandoverRecord record, ILocalizer loc)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(loc);
        string unverified = loc.Get("common.unverified");

        return record.Items.Select(i => new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [HandoverTemplateTags.ItemNo] = i.LineNo.ToString(CultureInfo.InvariantCulture),
            [HandoverTemplateTags.ItemName] = i.ItemName,
            [HandoverTemplateTags.ItemDescription] = i.Source == HandoverItemSource.Detected
                ? HandoverItemBuilder.ComposeDescription(i.Manufacturer, i.Model, unverified)
                : i.ItemName,
            [HandoverTemplateTags.ItemQuantity] = i.Quantity.ToString(CultureInfo.InvariantCulture),
            [HandoverTemplateTags.ItemType] = TypeText(i, loc),
            [HandoverTemplateTags.ItemManufacturer] = i.Manufacturer,
            [HandoverTemplateTags.ItemModel] = i.Model,
            [HandoverTemplateTags.ItemSerial] = i.SerialNumber,
            [HandoverTemplateTags.ItemAssetTag] = i.AssetTag,
            [HandoverTemplateTags.ItemCondition] = i.Condition == HandoverItemCondition.Unspecified
                ? string.Empty
                : loc.Get($"handover.condition.{i.Condition}"),
            [HandoverTemplateTags.ItemConditionNote] = i.ConditionNote,
        }).ToList();
    }

    /// <summary>First eight characters of the record id: short enough for paper, long enough to find the record.</summary>
    public static string FormReference(HandoverRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return record.RecordId.ToString("N")[..8].ToUpperInvariant();
    }

    private static string GpuText(CoreInventoryData c, string unverified)
    {
        List<string> names = c.Gpus.Select(g => HardwareValueValidator.CleanOrEmpty(g.Name)).Where(n => n.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToList();
        return names.Count > 0 ? string.Join(" + ", names) : unverified;
    }

    private static string TypeText(HandoverItem item, ILocalizer loc) =>
        string.IsNullOrWhiteSpace(item.TypeLabel) ? loc.Get($"handover.itemType.{item.ItemType}") : item.TypeLabel.Trim();

    private static string Pick(string? preferred, string? fallback) =>
        !string.IsNullOrWhiteSpace(preferred) ? preferred.Trim() : (fallback ?? string.Empty).Trim();

    /// <summary>A field the technician emptied stays empty; the earlier holder's details must not return to the form.</summary>
    private static string Given(string? entered, string? fromReport) => (entered ?? fromReport ?? string.Empty).Trim();

    private static string OrText(string value, string fallback) => value.Length > 0 ? value : fallback;

    private static string Or(string? value, string fallback)
    {
        string cleaned = HandoverSpecText.Clean(value);
        return cleaned.Length > 0 ? cleaned : fallback;
    }
}
