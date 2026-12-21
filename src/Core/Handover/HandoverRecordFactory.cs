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
            Organization = Pick(request.Organization, h.OrganizationName),
            DeliveryLocation = Pick(request.DeliveryLocation, h.DeliveryLocation),
            Department = Pick(request.Department, h.Department),
            RecipientName = recipient,
            RecipientKey = HandoverRecord.NormalizeKey(recipient),
            RecipientTitle = Pick(request.RecipientTitle, h.RecipientTitle),
            TechnicianName = Pick(request.TechnicianName, h.TechnicianName),
            TechnicianTitle = Pick(request.TechnicianTitle, h.TechnicianTitle),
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
            List<HandoverItem> detected = HandoverItemBuilder.BuildDetectedItems(report, loc);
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
        HandoverItem? device = record.Items.FirstOrDefault(i => i.Source == HandoverItemSource.Detected);
        string serial = HandoverItemBuilder.ResolveSystemSerial(report.Core);

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [HandoverTemplateTags.FormNo] = record.FormNo,
            [HandoverTemplateTags.FormDate] = record.FormDate.ToString("d", culture),
            [HandoverTemplateTags.FormType] = loc.Get($"handover.formType.{record.FormType}"),
            [HandoverTemplateTags.DeviceName] = record.FormNo,
            [HandoverTemplateTags.DeviceType] = device is null ? unverified : TypeText(device, loc),
            [HandoverTemplateTags.DeviceManufacturer] = Or(report.Core.Manufacturer, unverified),
            [HandoverTemplateTags.DeviceModel] = Or(report.Core.Model, unverified),
            [HandoverTemplateTags.DeviceSerial] = serial.Length > 0 ? serial : unverified,
            [HandoverTemplateTags.AssetTag] = report.Handover?.AssetTag ?? string.Empty,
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

        return record.Items.Select(i => new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [HandoverTemplateTags.ItemNo] = i.LineNo.ToString(CultureInfo.InvariantCulture),
            [HandoverTemplateTags.ItemName] = i.ItemName,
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

    private static string TypeText(HandoverItem item, ILocalizer loc) =>
        string.IsNullOrWhiteSpace(item.TypeLabel) ? loc.Get($"handover.itemType.{item.ItemType}") : item.TypeLabel.Trim();

    private static string Pick(string? preferred, string? fallback) =>
        !string.IsNullOrWhiteSpace(preferred) ? preferred.Trim() : (fallback ?? string.Empty).Trim();

    private static string Or(string? value, string fallback)
    {
        string cleaned = HardwareValueValidator.CleanOrEmpty(value);
        return cleaned.Length > 0 ? cleaned : fallback;
    }
}
