namespace ITDeviceReporting.Core.Models;

public enum FindingSeverity
{
    Informational = 0,
    Low = 1,
    Medium = 2,
    High = 3,
    Critical = 4
}

public sealed class DiskHealthTelemetry
{
    public string Model { get; set; } = string.Empty;
    public string HealthStatus { get; set; } = string.Empty;
    public bool? SmartFailurePredicted { get; set; }
    public DataReliability SmartReliability { get; set; } = DataReliability.Unavailable;
    public string SmartStatusText { get; set; } = string.Empty;
    public int? TemperatureC { get; set; }
    public int? WearPercent { get; set; }
    public long? ReadErrorsTotal { get; set; }
    public long? WriteErrorsTotal { get; set; }
    public int? PowerOnHours { get; set; }
}

public sealed class ServiceStateInfo
{
    public string ServiceName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string StartMode { get; set; } = string.Empty;
    public bool IsRunning { get; set; }
    public bool IsCritical { get; set; }
    public bool IsTriggerOrManual { get; set; }
}

public sealed class HealthTelemetryData
{
    // Hardware sensors
    public int? CpuTemperatureC { get; set; }
    public List<DiskHealthTelemetry> DiskHealth { get; set; } = [];

    // OS health
    public bool PendingReboot { get; set; }
    public List<string> PendingRebootReasons { get; set; } = [];
    public PendingRebootDetail PendingRebootInfo { get; set; } = new();
    public string LastHotFixId { get; set; } = string.Empty;
    public DateTimeOffset? LastHotFixDate { get; set; }
    public WindowsUpdateStatusInfo WindowsUpdateStatus { get; set; } = new();
    public List<ServiceStateInfo> CriticalServices { get; set; } = [];

    // Event log counts (30-day diagnostic window; app crashes last 30 days)
    public int EventLogWindowDays { get; set; } = 30;
    public int? CriticalEventCount30d { get; set; }
    public int? ImportantErrorEventCount30d { get; set; }
    public int? KernelPowerOrBugCheckCount { get; set; }
    public int? BsodEventCount { get; set; }
    public int? DiskErrorEventCount { get; set; }
    public int? WheaErrorEventCount { get; set; }
    public int? ServiceCrashEventCount { get; set; }
    /// <summary>Services with unexpected terminations (7031/7034), most frequent first, e.g. "Example Service (x3)".</summary>
    public List<string> ServiceCrashTopServices { get; set; } = [];
    public int? DisplayDriverResetCount { get; set; }
    public int? ApplicationCrashCount { get; set; }
    public List<SystemEventRecord> RecentImportantEvents { get; set; } = [];

    // BSOD / Minidump local inspection (strictly read-only metadata, never uploaded)
    public CrashDumpSummary CrashDumps { get; set; } = new();

    // Security controls
    public bool? DefenderRealTimeEnabled { get; set; }
    public string DefenderStatusText { get; set; } = string.Empty;
    public DataReliability DefenderReliability { get; set; } = DataReliability.Unavailable;
    public bool? FirewallDomainEnabled { get; set; }
    public bool? FirewallPrivateEnabled { get; set; }
    public bool? FirewallPublicEnabled { get; set; }
    public string FirewallSummaryText { get; set; } = string.Empty;
    public DataReliability FirewallReliability { get; set; } = DataReliability.Unavailable;
    public bool? UacEnabled { get; set; }
    public DataReliability UacReliability { get; set; } = DataReliability.Unavailable;
    public string WindowsUpdateSummaryText { get; set; } = string.Empty;
    public DataReliability WindowsUpdateReliability { get; set; } = DataReliability.Unavailable;

    // Network diagnostics (opt-in local LAN probe)
    public bool NetworkProbeExecuted { get; set; }
    public bool? GatewayPingSuccess { get; set; }
    public long? GatewayPingMs { get; set; }
    public string TestedGateway { get; set; } = string.Empty;
    public bool? DnsTcp53Success { get; set; }
    public string TestedDnsServer { get; set; } = string.Empty;
}

public sealed class HealthFinding
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Component { get; set; } = string.Empty;
    public string CurrentValue { get; set; } = string.Empty;
    public string ExpectedValue { get; set; } = string.Empty;
    public FindingSeverity Severity { get; set; } = FindingSeverity.Informational;
    public string CauseAndRisk { get; set; } = string.Empty;
    public string Recommendation { get; set; } = string.Empty;
    public string AdvancedInvestigation { get; set; } = string.Empty;
    public string StandardReference { get; set; } = string.Empty;
}

public sealed class CategoryScore
{
    public string Key { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public int Weight { get; set; }
    public int? Score { get; set; }
    public bool IsMeasured => Score.HasValue;
    public string Summary { get; set; } = string.Empty;
}

public sealed class SystemEventRecord
{
    public DateTimeOffset Timestamp { get; set; }
    public string Level { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public long EventId { get; set; }
    public string Category { get; set; } = string.Empty;
    public string MessageSummary { get; set; } = string.Empty;
}

public sealed class CrashDumpFileInfo
{
    public string FileName { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public DateTimeOffset Timestamp { get; set; }
    public double SizeMb { get; set; }
    public bool WithinLast30Days { get; set; }
    public string AnalysisNote { get; set; } = string.Empty;
}

public sealed class CrashDumpSummary
{
    public bool MinidumpFolderExists { get; set; }
    public bool MinidumpFolderAccessible { get; set; } = true;
    public int TotalDumpCount { get; set; }
    public int Last30DaysDumpCount { get; set; }
    public DateTimeOffset? LatestDumpTime { get; set; }
    public bool HasMemoryDmp { get; set; }
    public DateTimeOffset? MemoryDmpTime { get; set; }
    public double? MemoryDmpSizeMb { get; set; }
    public List<CrashDumpFileInfo> DumpFiles { get; set; } = [];
    public DataReliability Reliability { get; set; } = DataReliability.Verified;
    public string Note { get; set; } = string.Empty;
}

public sealed class InstalledUpdateInfo
{
    public string HotFixId { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string InstalledOn { get; set; } = string.Empty;
}

public sealed class WindowsUpdateStatusInfo
{
    public DateTimeOffset? LastSuccessfulUpdateDate { get; set; }
    public string LastSuccessfulUpdateTitle { get; set; } = string.Empty;
    public DateTimeOffset? LastDetectionDate { get; set; }
    public int? DaysBetweenCheckAndInstall { get; set; }
    public int TotalInstalledKbCount { get; set; }
    public List<InstalledUpdateInfo> RecentInstalledUpdates { get; set; } = [];
    public int? PendingUpdateCount { get; set; }
    public List<string> PendingUpdateTitles { get; set; } = [];
    public DataReliability PendingUpdatesReliability { get; set; } = DataReliability.Unavailable;
    public DataReliability Reliability { get; set; } = DataReliability.Unavailable;
    public string SummaryText { get; set; } = string.Empty;
}

public sealed class PendingRebootDetail
{
    public bool IsRebootPending { get; set; }
    public bool ComponentBasedServicing { get; set; }
    public bool WindowsUpdate { get; set; }
    public bool UpdateExeVolatile { get; set; }
    public int PendingFileRenameCount { get; set; }
    public List<string> Reasons { get; set; } = [];
}

public sealed class HealthAnalysisResult
{
    public int OverallScore { get; set; }
    public bool HasMeasuredScore { get; set; } = true;
    public string ScoreBandKey { get; set; } = string.Empty;
    public string ScoreBandLabel { get; set; } = string.Empty;

    /// <summary>
    /// Normalized 4-state health category: good, attention, critical, insufficient.
    /// </summary>
    public string StatusCategoryKey { get; set; } = "good";
    public string StatusCategoryLabel { get; set; } = string.Empty;

    /// <summary>
    /// Percentage (0–100) of diagnostic telemetry domains accessible under the current privilege context,
    /// tracked independently from hardware health so permission limits are clearly distinguished from faults.
    /// </summary>
    public int DataCoveragePercent { get; set; } = 100;
    public int MeasuredProbesCount { get; set; }
    public int TotalProbesCount { get; set; }
    public string DataCoverageSummary { get; set; } = string.Empty;

    public List<CategoryScore> Categories { get; set; } = [];
    public List<HealthFinding> Findings { get; set; } = [];
    public List<string> ImpactFactors { get; set; } = [];

    public int CriticalCount => Findings.Count(f => f.Severity == FindingSeverity.Critical);
    public int HighCount => Findings.Count(f => f.Severity == FindingSeverity.High);
    public int MediumCount => Findings.Count(f => f.Severity == FindingSeverity.Medium);
    public int LowCount => Findings.Count(f => f.Severity == FindingSeverity.Low);
    public int InfoCount => Findings.Count(f => f.Severity == FindingSeverity.Informational);
}

public static class StandardsCatalog
{
    public const string Iso19770 = "ISO/IEC 19770-1 (IT Asset Management)";
    public const string Iso27001 = "ISO/IEC 27001 / 27002 (Information Security Controls)";
    public const string NistCsf = "NIST CSF 2.0 (PR.DS / PR.PS / DE.CM)";
    public const string CisControls = "CIS Controls v8 (Controls 1, 4, 7, 10)";
    public const string MsBaseline = "Microsoft Windows Security Baselines";
}
