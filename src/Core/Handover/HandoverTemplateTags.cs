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

    /// <summary>Short code that links the paper form to its register record.</summary>
    public const string FormReference = "Form.Reference";
    public const string DeviceName = "Device.Name";
    public const string DeviceType = "Device.Type";
    public const string DeviceManufacturer = "Device.Manufacturer";
    public const string DeviceModel = "Device.Model";
    public const string DeviceSerial = "Device.Serial";

    /// <summary>Manufacturer and model without repeating the maker's name.</summary>
    public const string DeviceDescription = "Device.Description";
    public const string DeviceOs = "Device.Os";
    public const string DeviceCpu = "Device.Cpu";
    public const string DeviceRam = "Device.Ram";
    public const string DeviceStorage = "Device.Storage";
    public const string DeviceGpu = "Device.Gpu";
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

    /// <summary>Number of equipment lines, so nothing can be added to a signed form unnoticed.</summary>
    public const string ItemsCount = "Items.Count";

    public const string ItemNo = "Item.No";
    public const string ItemName = "Item.Name";
    public const string ItemQuantity = "Item.Quantity";

    /// <summary>Equipment name without the serial number (for forms that have a separate serial column).</summary>
    public const string ItemDescription = "Item.Description";
    public const string ItemType = "Item.Type";
    public const string ItemManufacturer = "Item.Manufacturer";
    public const string ItemModel = "Item.Model";
    public const string ItemSerial = "Item.Serial";
    public const string ItemAssetTag = "Item.AssetTag";
    public const string ItemCondition = "Item.Condition";
    public const string ItemConditionNote = "Item.ConditionNote";

    public static readonly IReadOnlySet<string> Fields = new HashSet<string>(StringComparer.Ordinal)
    {
        FormNo, FormDate, FormType, FormReference, DeviceName, DeviceType, DeviceManufacturer, DeviceModel, DeviceSerial, AssetTag,
        DeviceDescription, DeviceOs, DeviceCpu, DeviceRam, DeviceStorage, DeviceGpu,
        ReportDate, ReportId, Organization, DeliveryLocation, Department, RecipientName, RecipientTitle,
        TechnicianName, TechnicianTitle, TemporaryUntil, ReturnReason, Notes, ItemsCount,
    };

    public static readonly IReadOnlySet<string> ItemFields = new HashSet<string>(StringComparer.Ordinal)
    {
        ItemNo, ItemName, ItemDescription, ItemQuantity, ItemType, ItemManufacturer, ItemModel, ItemSerial, ItemAssetTag,
        ItemCondition, ItemConditionNote,
    };
}
