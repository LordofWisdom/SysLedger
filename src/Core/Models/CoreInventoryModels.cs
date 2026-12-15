namespace ITDeviceReporting.Core.Models;

public sealed class CoreInventoryData
{
    public string DeviceType { get; set; } = string.Empty;
    public string ComputerName { get; set; } = string.Empty;
    public string ActiveUser { get; set; } = string.Empty;
    public string Manufacturer { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string ManufacturerModel => $"{Manufacturer} {Model}".Trim();
    public string SerialNumber { get; set; } = string.Empty;
    public string SystemUuid { get; set; } = string.Empty;
    public string SystemSku { get; set; } = string.Empty;
    public bool IsVirtualMachine { get; set; }
    public string VirtualizationPlatform { get; set; } = string.Empty;
    public string HardwareBuildType { get; set; } = string.Empty;
    public string Motherboard { get; set; } = string.Empty;
    public string BiosManufacturer { get; set; } = string.Empty;
    public string BiosVersion { get; set; } = string.Empty;
    public string BiosReleaseDate { get; set; } = string.Empty;
    public string BiosSummary
    {
        get
        {
            string head = string.IsNullOrWhiteSpace(BiosManufacturer)
                ? BiosVersion
                : (string.IsNullOrWhiteSpace(BiosVersion) ? BiosManufacturer : $"{BiosManufacturer} {BiosVersion}");
            return string.IsNullOrWhiteSpace(BiosReleaseDate)
                ? head.Trim()
                : $"{head} ({BiosReleaseDate})".Trim();
        }
    }

    // CPU
    public string CpuName { get; set; } = string.Empty;
    public int CpuCores { get; set; }
    public int CpuLogicalProcessors { get; set; }
    public int CpuMaxClockMhz { get; set; }
    public int? CpuCurrentLoadPercent { get; set; }
    public string CpuSummary { get; set; } = string.Empty;

    // RAM
    public double InstalledRamGb { get; set; }
    public double TotalRamGb { get; set; }
    public double? FreeRamGb { get; set; }
    public string RamTotalSummary { get; set; } = string.Empty;
    public string RamModulesSummary { get; set; } = string.Empty;
    public List<RamModuleInfo> RamModules { get; set; } = [];

    // GPU
    public string GpuSummary { get; set; } = string.Empty;
    public List<GpuInfo> Gpus { get; set; } = [];

    // Monitors (core summary)
    public string MonitorsSummary { get; set; } = string.Empty;
    public string ResolutionSummary { get; set; } = string.Empty;

    // Storage
    public string StorageSummary { get; set; } = string.Empty;
    public string SystemDriveSummary { get; set; } = string.Empty;
    public List<PhysicalDiskInfo> PhysicalDisks { get; set; } = [];
    public List<LogicalDiskInfo> LogicalDisks { get; set; } = [];

    // Battery
    public BatteryInfo? Battery { get; set; }
    public string BatterySummary { get; set; } = string.Empty;

    // OS
    public string OsCaption { get; set; } = string.Empty;
    public string OsArchitecture { get; set; } = string.Empty;
    public string OsDisplayVersion { get; set; } = string.Empty;
    public string OsVersion { get; set; } = string.Empty;
    public string OsBuildNumber { get; set; } = string.Empty;
    public string OsSummary { get; set; } = string.Empty;
    public string OsInstallDate { get; set; } = string.Empty;
    public DateTimeOffset? LastBootTime { get; set; }
    public string LastBootText { get; set; } = string.Empty;
    public TimeSpan? Uptime { get; set; }
    public string UptimeText { get; set; } = string.Empty;

    // Network
    public string NetworkSummary { get; set; } = string.Empty;
    public List<NetworkAdapterInfo> NetworkAdapters { get; set; } = [];

    // Security & Licensing
    public SecuritySummary Security { get; set; } = new();

    /// <summary>
    /// Optional installed applications list populated only when ReportOptions.IncludeInstalledSoftware is true.
    /// </summary>
    public List<InstalledSoftwareInfo> InstalledSoftware { get; set; } = [];

    /// <summary>
    /// Standard 27-field ordered map preserving full compatibility with standard IT inventory output.
    /// Keys are localized field labels; values are formatted display strings.
    /// </summary>
    public List<KeyValuePair<string, string>> StandardFields { get; set; } = [];

    /// <summary>
    /// Grouped field keys (4 standard sections: Device, Hardware, OS &amp; Security, Network).
    /// </summary>
    public List<KeyValuePair<string, List<string>>> FieldGroups { get; set; } = [];

    /// <summary>
    /// Field-level verification confidence keyed by canonical field identifier.
    /// </summary>
    public Dictionary<string, DataReliability> FieldReliabilities { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class RamModuleInfo
{
    public string Slot { get; set; } = string.Empty;
    public string Manufacturer { get; set; } = string.Empty;
    public string PartNumber { get; set; } = string.Empty;
    public string SerialNumber { get; set; } = string.Empty;
    public double CapacityGb { get; set; }
    public int SpeedMhz { get; set; }
    public int ConfiguredSpeedMhz { get; set; }
    public string MemoryType { get; set; } = string.Empty;
    public DataReliability Reliability { get; set; } = DataReliability.Verified;
}

public sealed class GpuInfo
{
    public string Name { get; set; } = string.Empty;
    public string DriverVersion { get; set; } = string.Empty;
    public string WddmDriverVersion { get; set; } = string.Empty;
    public string DriverDate { get; set; } = string.Empty;
    public string PnpDeviceId { get; set; } = string.Empty;
    public double? VramGb { get; set; }
    public double? VramUsedGb { get; set; }
    public int? TemperatureC { get; set; }
    public int? UtilizationPercent { get; set; }
    public int? EstimatedCudaCores { get; set; }
    public string Status { get; set; } = string.Empty;
    public DataReliability Reliability { get; set; } = DataReliability.Verified;
}

public sealed class PhysicalDiskInfo
{
    public string Model { get; set; } = string.Empty;
    public string Manufacturer { get; set; } = string.Empty;
    public string MediaType { get; set; } = string.Empty;
    public string BusType { get; set; } = string.Empty;
    public double SizeGb { get; set; }
    public string SerialNumber { get; set; } = string.Empty;
    public string FirmwareVersion { get; set; } = string.Empty;
    public string HealthStatus { get; set; } = string.Empty;
    public string OperationalStatus { get; set; } = string.Empty;
    public int? DeviceNumber { get; set; }
    public bool IsSystemDisk { get; set; }
    public DataReliability Reliability { get; set; } = DataReliability.Verified;
}

public sealed class LogicalDiskInfo
{
    public string DriveLetter { get; set; } = string.Empty;
    public string VolumeName { get; set; } = string.Empty;
    public string FileSystem { get; set; } = string.Empty;
    public double TotalGb { get; set; }
    public double FreeGb { get; set; }
    public double FreePercent => TotalGb <= 0 ? 0 : Math.Round(FreeGb * 100.0 / TotalGb, 1);
}

public sealed class NetworkAdapterInfo
{
    public string Description { get; set; } = string.Empty;
    public string MacAddress { get; set; } = string.Empty;
    public string IpAddresses { get; set; } = string.Empty;
    public string DefaultGateway { get; set; } = string.Empty;
    public string DnsServers { get; set; } = string.Empty;
    public bool DhcpEnabled { get; set; }
    public bool IsUp { get; set; }
    public string DriverVersion { get; set; } = string.Empty;
    public string LinkSpeed { get; set; } = string.Empty;
}

public sealed class BatteryInfo
{
    public string Name { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int? ChargePercent { get; set; }
    public int? DesignCapacityMwh { get; set; }
    public int? FullChargeCapacityMwh { get; set; }
    public int? CycleCount { get; set; }
    public double? HealthPercent =>
        DesignCapacityMwh is > 0 && FullChargeCapacityMwh is > 0
            ? Math.Min(100.0, Math.Round(FullChargeCapacityMwh.Value * 100.0 / DesignCapacityMwh.Value, 1))
            : null;
    public double? WearPercent => HealthPercent.HasValue ? Math.Round(Math.Max(0, 100.0 - HealthPercent.Value), 1) : null;
}

public sealed class SecuritySummary
{
    public string JoinStatusText { get; set; } = string.Empty;
    public bool IsDomainJoined { get; set; }
    public bool IsEntraIdJoined { get; set; }
    public bool IsWorkplaceJoined { get; set; }
    public string WorkplaceTenantName { get; set; } = string.Empty;
    public DataReliability JoinStatusReliability { get; set; } = DataReliability.Verified;
    public string SecureBootText { get; set; } = string.Empty;
    public bool? SecureBootEnabled { get; set; }
    public DataReliability SecureBootReliability { get; set; } = DataReliability.Unavailable;
    public string TpmText { get; set; } = string.Empty;
    public bool? TpmPresent { get; set; }
    public bool? TpmReady { get; set; }
    public string TpmSpecVersion { get; set; } = string.Empty;
    public DataReliability TpmReliability { get; set; } = DataReliability.Unavailable;
    public string BitLockerText { get; set; } = string.Empty;
    public bool? BitLockerProtected { get; set; }
    public DataReliability BitLockerReliability { get; set; } = DataReliability.Unavailable;
    public string AntivirusText { get; set; } = string.Empty;
    public bool? AntivirusActive { get; set; }
    public DataReliability AntivirusReliability { get; set; } = DataReliability.Unavailable;
    public string LicenseText { get; set; } = string.Empty;
    public int? LicenseStatusCode { get; set; }
    public string LicenseName { get; set; } = string.Empty;
    public DataReliability LicenseReliability { get; set; } = DataReliability.Unavailable;
}

public sealed class InstalledSoftwareInfo
{
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string Publisher { get; set; } = string.Empty;
    public string InstallDate { get; set; } = string.Empty;
    public string Scope { get; set; } = string.Empty;
    public string Architecture { get; set; } = string.Empty;
    public string InstallerType { get; set; } = string.Empty;
}
