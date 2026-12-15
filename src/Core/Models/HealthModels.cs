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
    public string LastHotFixId { get; set; } = string.Empty;
    public DateTimeOffset? LastHotFixDate { get; set; }
    public List<ServiceStateInfo> CriticalServices { get; set; } = [];

    // Event log counts (last 14 days; app crashes last 7 days)
    public int? KernelPowerOrBugCheckCount { get; set; }
    public int? DiskErrorEventCount { get; set; }
    public int? WheaErrorEventCount { get; set; }
    public int? DisplayDriverResetCount { get; set; }
    public int? ApplicationCrashCount { get; set; }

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

    // Network diagnostics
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

public sealed class HealthAnalysisResult
{
    public int OverallScore { get; set; }
    public string ScoreBandKey { get; set; } = string.Empty;
    public string ScoreBandLabel { get; set; } = string.Empty;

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
