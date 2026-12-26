namespace ITDeviceReporting.Core.Models;

public enum ReportMode
{
    Standard = 0,
    Advanced = 1,
    OnePageSummary = 2
}

/// <summary>
/// Optional corporate branding and asset handover metadata (also feeds handover forms, see Core/Handover).
/// When empty, reports omit handover rows cleanly without adding visual clutter.
/// </summary>
public sealed class CorporateHandoverMetadata
{
    public string OrganizationName { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public string AssetTag { get; set; } = string.Empty;
    public string AssignedTo { get; set; } = string.Empty;
    public string TechnicianName { get; set; } = string.Empty;

    /// <summary>Where the equipment is handed over (handover forms; masked like the organization).</summary>
    public string DeliveryLocation { get; set; } = string.Empty;

    /// <summary>Job title of the person receiving the equipment (handover forms).</summary>
    public string RecipientTitle { get; set; } = string.Empty;

    /// <summary>Job title of the technician handing over the equipment (handover forms).</summary>
    public string TechnicianTitle { get; set; } = string.Empty;

    /// <summary>
    /// Optional physical condition code: empty (unspecified/blank checkbox), "Good", "MinorWear", or "Damaged".
    /// </summary>
    public string PhysicalCondition { get; set; } = string.Empty;

    public string Notes { get; set; } = string.Empty;

    public bool HasAnyValue =>
        !string.IsNullOrWhiteSpace(OrganizationName) ||
        !string.IsNullOrWhiteSpace(Department) ||
        !string.IsNullOrWhiteSpace(AssetTag) ||
        !string.IsNullOrWhiteSpace(AssignedTo) ||
        !string.IsNullOrWhiteSpace(TechnicianName) ||
        !string.IsNullOrWhiteSpace(DeliveryLocation) ||
        !string.IsNullOrWhiteSpace(RecipientTitle) ||
        !string.IsNullOrWhiteSpace(TechnicianTitle) ||
        !string.IsNullOrWhiteSpace(PhysicalCondition) ||
        !string.IsNullOrWhiteSpace(Notes);
}

public sealed class ReportOptions
{
    public ReportMode Mode { get; set; } = ReportMode.Standard;
    public string LanguageCode { get; set; } = "tr-TR";
    public string OutputDirectory { get; set; } = string.Empty;
    public bool IsAdministrator { get; set; }
    public string TargetUser { get; set; } = string.Empty;
    public string ComputerName { get; set; } = Environment.MachineName;

    /// <summary>
    /// When true, stores files inside PDF/, HTML/, Archive/ subfolders and records metadata in Reports_Index.json.
    /// </summary>
    public bool UseStructuredArchive { get; set; }

    /// <summary>
    /// Controls whether DOCX output is generated for Standard and Advanced modes (ignored in OnePageSummary).
    /// </summary>
    public bool IncludeDocx { get; set; } = true;

    /// <summary>
    /// When true, collects a read-only summary of installed applications from Windows Uninstall registry keys.
    /// Enabled by default in v0.9.2 so Windows 10/11 application inventories are captured reliably.
    /// </summary>
    public bool IncludeInstalledSoftware { get; set; } = true;

    /// <summary>
    /// When true, masks sensitive identifiers (serial numbers, UUID, MAC, IPv4/IPv6, USB instance IDs, username, local paths)
    /// for safer sharing in external tickets or public issue reports.
    /// </summary>
    public bool MaskSensitiveData { get; set; }

    /// <summary>
    /// Optional secret for the masked computer-name alias. When null, the per-installation key from
    /// MaskAliasKeyStore is used (stored under %LocalAppData%\ITDeviceReporting). Intended for tests.
    /// </summary>
    public byte[]? MaskAliasKey { get; set; }

    /// <summary>
    /// Opt-in local LAN connectivity probe in Advanced mode (Gateway ICMP Ping + DNS TCP 53).
    /// Disabled by default (false) to guarantee strictly zero outbound network traffic during data collection.
    /// </summary>
    public bool EnableNetworkProbe { get; set; }

    /// <summary>
    /// Optional corporate header / asset handover metadata.
    /// </summary>
    public CorporateHandoverMetadata? Handover { get; set; }
}

public sealed class CollectionWarning
{
    public string Category { get; set; } = string.Empty;
    public string FieldName { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.Now;
}

public sealed class ReportProgress
{
    public int CurrentStep { get; set; }
    public int TotalSteps { get; set; }
    public string StepMessage { get; set; } = string.Empty;
    public int Percent => TotalSteps <= 0 ? 0 : Math.Clamp((int)Math.Round(CurrentStep * 100.0 / TotalSteps), 0, 100);
    public CollectionWarning? LatestWarning { get; set; }
}

public sealed class ReportOutputFiles
{
    public string ReportId { get; set; } = string.Empty;
    public string OutputDirectory { get; set; } = string.Empty;
    public string BaseFileName { get; set; } = string.Empty;
    public string HtmlPath { get; set; } = string.Empty;
    public string PdfPath { get; set; } = string.Empty;
    public string PdfSkippedReason { get; set; } = string.Empty;
    public string DocxPath { get; set; } = string.Empty;
    public string CsvPath { get; set; } = string.Empty;
    public string JsonPath { get; set; } = string.Empty;
}

public sealed class FullDeviceReport
{
    public string AppVersion { get; set; } = ITDeviceReporting.Core.AppInfo.Version;
    public bool IsMasked { get; set; }
    public bool SoftwareScanEnabled { get; set; }

    /// <summary>False when the report was made with the installed applications option off; reports then say so.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasSoftwareInventory => SoftwareScanEnabled || Core.InstalledSoftware.Count > 0;
    public ReportMode Mode { get; set; } = ReportMode.Standard;
    public string LanguageCode { get; set; } = "tr-TR";
    public DateTimeOffset GeneratedAt { get; set; } = DateTimeOffset.Now;
    public bool IsAdministrator { get; set; }
    public string ComputerName { get; set; } = string.Empty;
    public string TargetUser { get; set; } = string.Empty;
    public CorporateHandoverMetadata? Handover { get; set; }
    public CoreInventoryData Core { get; set; } = new();
    public PeripheralInventoryData? Peripherals { get; set; }
    public HealthTelemetryData? Telemetry { get; set; }
    public HealthAnalysisResult? Health { get; set; }
    public List<CollectionWarning> Warnings { get; set; } = [];
    public ReportOutputFiles Files { get; set; } = new();
}
