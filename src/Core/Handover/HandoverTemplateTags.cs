namespace ITDeviceReporting.Core.Handover;

/// <summary>
/// Tag names a handover .docx template may contain, written as {{Name}}. Names are fixed English keys so a
/// template keeps working when the app language changes (Turkish meanings: docs/HANDOVER_TEMPLATES.md).
/// </summary>
public static class HandoverTemplateTags
{
    public const string FormNo = "Form.No";
    public const string FormDate = "Form.Date";
    public const string FormType = "Form.Type";
    public const string DeviceName = "Device.Name";
    public const string DeviceType = "Device.Type";
    public const string DeviceManufacturer = "Device.Manufacturer";
    public const string DeviceModel = "Device.Model";
    public const string DeviceSerial = "Device.Serial";
    public const string AssetTag = "Asset.Tag";
    public const string ReportDate = "Report.Date";
    public const string ReportId = "Report.Id";
    public const string Organization = "Organization";
    public const string DeliveryLocation = "DeliveryLocation";
    public const string Department = "Department";
    public const string RecipientName = "Recipient.Name";
    public const string RecipientTitle = "Recipient.Title";
    public const string TechnicianName = "Technician.Name";
    public const string TechnicianTitle = "Technician.Title";
    public const string TemporaryUntil = "Temporary.Until";
    public const string ReturnReason = "Return.Reason";
    public const string Notes = "Notes";

    /// <summary>Marks the table row that is repeated once per equipment line.</summary>
    public const string ItemsStart = "#Items";
    public const string ItemsEnd = "/Items";

    public const string ItemNo = "Item.No";
    public const string ItemName = "Item.Name";
    public const string ItemQuantity = "Item.Quantity";
    public const string ItemType = "Item.Type";
    public const string ItemManufacturer = "Item.Manufacturer";
    public const string ItemModel = "Item.Model";
    public const string ItemSerial = "Item.Serial";
    public const string ItemAssetTag = "Item.AssetTag";
    public const string ItemCondition = "Item.Condition";
    public const string ItemConditionNote = "Item.ConditionNote";

    public static readonly IReadOnlySet<string> Fields = new HashSet<string>(StringComparer.Ordinal)
    {
        FormNo, FormDate, FormType, DeviceName, DeviceType, DeviceManufacturer, DeviceModel, DeviceSerial, AssetTag,
        ReportDate, ReportId, Organization, DeliveryLocation, Department, RecipientName, RecipientTitle,
        TechnicianName, TechnicianTitle, TemporaryUntil, ReturnReason, Notes,
    };

    public static readonly IReadOnlySet<string> ItemFields = new HashSet<string>(StringComparer.Ordinal)
    {
        ItemNo, ItemName, ItemQuantity, ItemType, ItemManufacturer, ItemModel, ItemSerial, ItemAssetTag,
        ItemCondition, ItemConditionNote,
    };
}
