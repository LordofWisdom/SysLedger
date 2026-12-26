using System.Globalization;
using System.Text.Json.Serialization;
using ITDeviceReporting.Core.Models;

namespace ITDeviceReporting.Core.Handover;

/// <summary>
/// Kind of asset handover document. Stored as a stable English code so analytics tools can group on it.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<HandoverFormType>))]
public enum HandoverFormType
{
    Assign = 0,
    Additional = 1,
    Temporary = 2,
    Return = 3,
    TemporaryReturn = 4,
    ConditionReport = 5
}

/// <summary>
/// Stable equipment category codes. Display names come from localization (handover.itemType.*).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<HandoverItemType>))]
public enum HandoverItemType
{
    Other = 0,
    Laptop = 1,
    Desktop = 2,
    AllInOne = 3,
    Tablet = 4,
    Server = 5,
    Monitor = 6,
    Keyboard = 7,
    Mouse = 8,
    Charger = 9,
    Cable = 10,
    Dock = 11,
    IpPhone = 12,
    Headset = 13
}

[JsonConverter(typeof(JsonStringEnumConverter<HandoverReturnReason>))]
public enum HandoverReturnReason
{
    None = 0,
    RoleChange = 1,
    Termination = 2,
    CompanyRequest = 3,
    FaultOrEndOfLife = 4,
    Other = 5
}

[JsonConverter(typeof(JsonStringEnumConverter<HandoverItemCondition>))]
public enum HandoverItemCondition
{
    Unspecified = 0,
    Good = 1,
    Damaged = 2,
    Missing = 3
}

[JsonConverter(typeof(JsonStringEnumConverter<HandoverItemSource>))]
public enum HandoverItemSource
{
    Manual = 0,
    Detected = 1
}

/// <summary>
/// One equipment line on a handover form (one row in handover_items.csv).
/// </summary>
public sealed class HandoverItem
{
    public int LineNo { get; set; }
    public HandoverItemType ItemType { get; set; }

    /// <summary>Optional free-text type shown on the form instead of the localized category name (e.g. "HDMI cable").</summary>
    public string TypeLabel { get; set; } = string.Empty;

    public string ItemName { get; set; } = string.Empty;
    public string Manufacturer { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string SerialNumber { get; set; } = string.Empty;
    public string AssetTag { get; set; } = string.Empty;
    public int Quantity { get; set; } = 1;
    public HandoverItemSource Source { get; set; }
    public HandoverItemCondition Condition { get; set; }
    public string ConditionNote { get; set; } = string.Empty;
}

/// <summary>
/// Immutable record of one generated handover form. Written once as &lt;name&gt;.handover.json; the analytics
/// CSV files are always rebuilt from these records. Schema changes only append fields (SchemaVersion).
/// </summary>
public sealed class HandoverRecord
{
    public const int CurrentSchemaVersion = 1;

    public Guid RecordId { get; set; } = Guid.NewGuid();
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public HandoverFormType FormType { get; set; }

    /// <summary>Form number. By convention the computer name of the handed-over device.</summary>
    public string FormNo { get; set; } = string.Empty;

    public DateOnly FormDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public string Organization { get; set; } = string.Empty;
    public string DeliveryLocation { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public string RecipientName { get; set; } = string.Empty;

    /// <summary>Join key for analytics: trimmed, single-spaced, upper-cased with tr-TR rules.</summary>
    public string RecipientKey { get; set; } = string.Empty;

    public string RecipientTitle { get; set; } = string.Empty;
    public string TechnicianName { get; set; } = string.Empty;
    public string TechnicianTitle { get; set; } = string.Empty;
    public DateOnly? TemporaryUntil { get; set; }
    public HandoverReturnReason ReturnReason { get; set; }

    /// <summary>For returns: the RecordId of the handover being returned.</summary>
    public Guid? RelatedRecordId { get; set; }

    /// <summary>For corrections: the RecordId this record replaces.</summary>
    public Guid? Supersedes { get; set; }

    public string ReportId { get; set; } = string.Empty;
    public string TemplateName { get; set; } = string.Empty;
    public string TemplateSha256 { get; set; } = string.Empty;
    public string AppVersion { get; set; } = AppInfo.Version;
    public List<HandoverItem> Items { get; set; } = [];

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>
    /// Builds a stable person key so "Ad Soyad" and "AD  SOYAD" join to the same person in analytics tools.
    /// </summary>
    public static string NormalizeKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        string collapsed = string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return collapsed.ToUpper(Turkish);
    }
}

/// <summary>
/// User input for one handover form that the device report cannot provide.
/// </summary>
public sealed class HandoverFormRequest
{
    public HandoverFormType FormType { get; set; } = HandoverFormType.Assign;
    public DateOnly FormDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public string RecipientName { get; set; } = string.Empty;

    // Null takes the value entered with the report; an empty text means the technician cleared the field on purpose.
    public string? RecipientTitle { get; set; }
    public string? TechnicianName { get; set; }
    public string? TechnicianTitle { get; set; }
    public string? Organization { get; set; }
    public string? DeliveryLocation { get; set; }
    public string? Department { get; set; }

    public DateOnly? TemporaryUntil { get; set; }
    public HandoverReturnReason ReturnReason { get; set; }
    public Guid? RelatedRecordId { get; set; }
    public Guid? Supersedes { get; set; }

    /// <summary>Asset number typed in the handover window; null keeps the one entered with the report.</summary>
    public string? AssetTag { get; set; }

    /// <summary>
    /// Peripherals read when the form was opened, for reports that do not contain any (only the Advanced report does).
    /// Null uses the peripherals stored in the report.
    /// </summary>
    public PeripheralInventoryData? ConnectedPeripherals { get; set; }

    /// <summary>When true, the computer and the detected external equipment are listed first.</summary>
    public bool IncludeDetectedItems { get; set; } = true;

    /// <summary>Zero-based positions of detected items (computer first, then external equipment) the technician left out.</summary>
    public HashSet<int> ExcludedDetectedItems { get; } = [];

    /// <summary>Condition the technician recorded for detected items, by the same zero-based position.</summary>
    public Dictionary<int, HandoverItemCondition> DetectedItemConditions { get; } = [];

    /// <summary>Accessories and other equipment entered by the technician.</summary>
    public List<HandoverItem> ManualItems { get; set; } = [];
}
