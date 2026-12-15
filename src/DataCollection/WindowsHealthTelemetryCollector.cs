using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.ServiceProcess;
using ITDeviceReporting.Core.Interfaces;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;
using Microsoft.Win32;

namespace ITDeviceReporting.DataCollection;

public sealed class WindowsHealthTelemetryCollector : IHealthTelemetryCollector
{
    private readonly WmiClient _wmi;

    // (ServiceName, DisplayName, IsCritical, IsTriggerOrManualByDefault)
    private static readonly (string Name, string Display, bool Critical, bool TriggerStart)[] TrackedServices =
    [
        ("WinDefend", "Microsoft Defender Antivirus", true, false),
        ("mpssvc", "Windows Defender Firewall", true, false),
        ("wuauserv", "Windows Update", true, true),
        ("EventLog", "Windows Event Log", true, false),
        ("W32Time", "Windows Time", false, true),
        ("Dhcp", "DHCP Client", true, false),
        ("Dnscache", "DNS Client", true, false),
        ("CryptSvc", "Cryptographic Services", true, false),
        ("BITS", "Background Intelligent Transfer", false, true)
    ];

    private static readonly HashSet<string> StorageEventProviders = new(StringComparer.OrdinalIgnoreCase)
    {
        "disk",
        "Ntfs",
        "Microsoft-Windows-Ntfs",
        "storahci",
        "stornvme",
        "iaStorA",
        "iaStorV",
        "iaStorAC",
        "iaStorVD",
        "nvme",
        "atapi",
        "partmgr",
        "volmgr",
        "volmgrx",
        "volsnap",
        "Virtual Disk Service",
        "Microsoft-Windows-Storage-Storport",
        "spaceport"
    };

    private static readonly HashSet<string> DisplayDriverProviders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Display",
        "nvlddmkm",
        "amdkmdag",
        "amdwddmg",
        "igfx",
        "igfxn",
        "BasicDisplay"
    };

    public WindowsHealthTelemetryCollector(WmiClient wmi)
    {
        _wmi = wmi;
    }

    public Task<HealthTelemetryData> CollectAsync(
        CoreInventoryData core,
        ReportOptions options,
        ILocalizer localizer,
        IList<CollectionWarning> warnings,
        CancellationToken cancellationToken)
    {
        return Task.Run(() => CollectInternal(core, options, localizer, warnings, cancellationToken), cancellationToken);
    }

    private HealthTelemetryData CollectInternal(
        CoreInventoryData core,
        ReportOptions options,
        ILocalizer loc,
        IList<CollectionWarning> warnings,
        CancellationToken ct)
    {
        var data = new HealthTelemetryData();

        // 1. CPU / ACPI Thermal Zone temperature (optional; many OEMs do not expose or require admin)
        WmiRow? tz = _wmi.Query(@"root\wmi", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature", "Health", "CpuTemperature", warnings, false).FirstOrDefault();
        int? rawTemp = tz?.GetInt("CurrentTemperature");
        if (rawTemp is > 2732 and < 4000)
        {
            int c = (int)Math.Round((rawTemp.Value / 10.0) - 273.15);
            if (c is > 5 and < 125)
            {
                data.CpuTemperatureC = c;
            }
        }

        ct.ThrowIfCancellationRequested();

        // 2. SMART FailurePredictStatus + StorageReliabilityCounter (never declare SMART Healthy if unreadable)
        CollectDiskTelemetry(core, data, options.IsAdministrator, loc, warnings);

        // 3. Authoritative Pending Reboot checks (read-only registry; ignores harmless temp file rename cleanup)
        CheckPendingReboot(data);

        // 4. Last HotFix (Windows Update)
        CollectLastHotFix(data, loc, warnings);

        // 5. Critical Services (read-only ServiceController + StartType from registry)
        CollectServices(data, warnings);

        ct.ThrowIfCancellationRequested();

        // 6. Event Viewer (strictly filtered by provider + severity to eliminate false positives)
        CollectEventLogMetrics(data, warnings);

        // 7. Defender, Firewall, UAC
        CollectSecurityTelemetry(data, loc, warnings);

        ct.ThrowIfCancellationRequested();

        // 8. Network diagnostics (Gateway Ping + DNS TCP 53)
        CollectNetworkDiagnostics(core, data);

        return data;
    }

    private void CollectDiskTelemetry(
        CoreInventoryData core,
        HealthTelemetryData data,
        bool isAdministrator,
        ILocalizer loc,
        IList<CollectionWarning> warnings)
    {
        IReadOnlyList<WmiRow> smartRows = _wmi.Query(@"root\wmi", "SELECT InstanceName, PredictFailure FROM MSStorageDriver_FailurePredictStatus", "Health", "SMART", warnings, false);
        IReadOnlyList<WmiRow> relRows = _wmi.Query(@"root\Microsoft\Windows\Storage", "SELECT DeviceId, Temperature, Wear, ReadErrorsTotal, WriteErrorsTotal, PowerOnHours FROM MSFT_StorageReliabilityCounter", "Health", "StorageReliability", warnings, false);

        for (int i = 0; i < core.PhysicalDisks.Count; i++)
        {
            PhysicalDiskInfo disk = core.PhysicalDisks[i];
            WmiRow? smart = i < smartRows.Count ? smartRows[i] : null;
            WmiRow? rel = relRows.FirstOrDefault(r => disk.DeviceNumber.HasValue && r.GetString("DeviceId") == disk.DeviceNumber.Value.ToString(CultureInfo.InvariantCulture));
            if (rel is null && core.PhysicalDisks.Count == 1 && relRows.Count == 1)
            {
                rel = relRows[0];
            }

            bool? predictFail = smart?.GetBool("PredictFailure");
            int? temp = rel?.GetInt("Temperature");
            if (temp is <= 0 or >= 120) temp = null; // Reject 0 °C or impossible sensor values
            int? wear = rel?.GetInt("Wear");
            long? readErr = rel?.GetLong("ReadErrorsTotal");
            long? writeErr = rel?.GetLong("WriteErrorsTotal");
            int? powerOn = rel?.GetInt("PowerOnHours");

            bool hasAnySmart = predictFail.HasValue || temp.HasValue || wear.HasValue || readErr.HasValue || writeErr.HasValue || powerOn.HasValue;
            DataReliability smartRel = hasAnySmart ? DataReliability.Verified : DataReliability.Unavailable;

            string smartText;
            if (predictFail == true)
            {
                smartText = loc.Get("common.smartFailed");
            }
            else if (hasAnySmart)
            {
                smartText = loc.Get("common.smartHealthy");
            }
            else
            {
                smartText = isAdministrator
                    ? loc.Get("common.smartUnavailable")
                    : loc.Get("common.smartAdminRequired");
            }

            data.DiskHealth.Add(new DiskHealthTelemetry
            {
                Model = disk.Model,
                HealthStatus = disk.HealthStatus,
                SmartFailurePredicted = predictFail,
                SmartReliability = smartRel,
                SmartStatusText = smartText,
                TemperatureC = temp,
                WearPercent = wear,
                ReadErrorsTotal = readErr,
                WriteErrorsTotal = writeErr,
                PowerOnHours = powerOn
            });
        }
    }

    private static void CheckPendingReboot(HealthTelemetryData data)
    {
        try
        {
            using RegistryKey? cbs = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
            if (cbs is not null) data.PendingRebootReasons.Add("Component Based Servicing");

            using RegistryKey? wu = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
            if (wu is not null) data.PendingRebootReasons.Add("Windows Update");

            using RegistryKey? updates = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Updates");
            object? volatileVal = updates?.GetValue("UpdateExeVolatile");
            if (volatileVal is not null && Convert.ToInt32(volatileVal) != 0)
            {
                data.PendingRebootReasons.Add("Windows Updates (UpdateExeVolatile)");
            }

            // Note: PendingFileRenameOperations routinely holds temp-file deletions from installers/updaters
            // and is intentionally NOT treated as a pending OS servicing reboot to avoid false positives.
            data.PendingReboot = data.PendingRebootReasons.Count > 0;
        }
        catch
        {
            // Ignore registry permission errors
        }
    }

    private void CollectLastHotFix(HealthTelemetryData data, ILocalizer loc, IList<CollectionWarning> warnings)
    {
        IReadOnlyList<WmiRow> fixes = _wmi.Query(@"root\cimv2", "SELECT HotFixID, InstalledOn FROM Win32_QuickFixEngineering", "OS", "WindowsUpdate", warnings, false);
        DateTimeOffset? latest = null;
        string latestId = string.Empty;

        foreach (WmiRow f in fixes)
        {
            string rawDate = f.GetString("InstalledOn");
            if (DateTimeOffset.TryParse(rawDate, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out DateTimeOffset dt) ||
                DateTimeOffset.TryParse(rawDate, out dt))
            {
                if (!latest.HasValue || dt > latest.Value)
                {
                    latest = dt;
                    latestId = f.GetString("HotFixID");
                }
            }
        }

        data.LastHotFixId = latestId;
        data.LastHotFixDate = latest;
        data.WindowsUpdateReliability = latest.HasValue ? DataReliability.Verified : DataReliability.Unavailable;
        data.WindowsUpdateSummaryText = latest.HasValue
            ? $"{latestId} ({latest.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)})"
            : loc.Get("common.unavailable");
    }

    private static void CollectServices(HealthTelemetryData data, IList<CollectionWarning> warnings)
    {
        foreach ((string name, string display, bool critical, bool triggerStart) in TrackedServices)
        {
            try
            {
                using var sc = new ServiceController(name);
                ServiceControllerStatus st = sc.Status;
                string startMode = ReadServiceStartMode(name);
                bool isManual = triggerStart || startMode.Equals("Manual", StringComparison.OrdinalIgnoreCase);

                data.CriticalServices.Add(new ServiceStateInfo
                {
                    ServiceName = name,
                    DisplayName = display,
                    Status = st.ToString(),
                    StartMode = startMode,
                    IsRunning = st == ServiceControllerStatus.Running,
                    IsCritical = critical,
                    IsTriggerOrManual = isManual
                });
            }
            catch (Exception ex)
            {
                warnings.Add(new CollectionWarning { Category = "OS", FieldName = $"Service:{name}", Reason = ex.Message });
            }
        }
    }

    private static string ReadServiceStartMode(string serviceName)
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{serviceName}");
            object? val = key?.GetValue("Start");
            if (val is null) return "Unknown";
            return Convert.ToInt32(val) switch
            {
                0 => "Boot",
                1 => "System",
                2 => "Automatic",
                3 => "Manual",
                4 => "Disabled",
                _ => "Unknown"
            };
        }
        catch
        {
            return "Unknown";
        }
    }

    private static void CollectEventLogMetrics(HealthTelemetryData data, IList<CollectionWarning> warnings)
    {
        DateTime cutoff14 = DateTime.Now.AddDays(-14);
        DateTime cutoff7 = DateTime.Now.AddDays(-7);

        try
        {
            var crashTimestamps = new List<DateTime>();
            int diskErr = 0, whea = 0, displayReset = 0;

            using var sysLog = new EventLog("System");
            int count = sysLog.Entries.Count;
            // Scan backwards from newest for performance; stop once older than 14 days
            for (int i = count - 1; i >= 0; i--)
            {
                EventLogEntry e = sysLog.Entries[i];
                if (e.TimeGenerated < cutoff14) break;

                long id = e.InstanceId & 0xFFFF;
                string source = e.Source ?? string.Empty;
                bool isErrorOrWarn = e.EntryType is EventLogEntryType.Error or EventLogEntryType.Warning or EventLogEntryType.FailureAudit;

                if (!isErrorOrWarn) continue;

                // 1. Unexpected shutdown (Kernel-Power 41) or BugCheck (1001) — deduplicate paired events within 3 minutes
                if ((id == 41 && source.Contains("Kernel-Power", StringComparison.OrdinalIgnoreCase)) ||
                    (id == 1001 && (source.Contains("BugCheck", StringComparison.OrdinalIgnoreCase) ||
                                    source.Contains("WER-SystemErrorReporting", StringComparison.OrdinalIgnoreCase))))
                {
                    bool alreadyCounted = crashTimestamps.Any(t => Math.Abs((t - e.TimeGenerated).TotalMinutes) <= 3.0);
                    if (!alreadyCounted)
                    {
                        crashTimestamps.Add(e.TimeGenerated);
                    }
                }
                // 2. Disk / Storage errors ONLY from genuine storage providers (never Kernel-Processor-Power or GPU nvlddmkm!)
                else if (id is 7 or 11 or 51 or 55 or 129 or 153 or 157 &&
                         StorageEventProviders.Contains(source))
                {
                    diskErr++;
                }
                // 3. WHEA Hardware errors
                else if (id is 17 or 18 or 19 or 20 or 47 &&
                         source.Contains("WHEA", StringComparison.OrdinalIgnoreCase))
                {
                    whea++;
                }
                // 4. Display driver reset / TDR / GPU error
                else if ((id == 4101 && source.Equals("Display", StringComparison.OrdinalIgnoreCase)) ||
                         (id is 14 or 153 && DisplayDriverProviders.Contains(source) && e.EntryType == EventLogEntryType.Error))
                {
                    displayReset++;
                }
            }

            data.KernelPowerOrBugCheckCount = crashTimestamps.Count;
            data.DiskErrorEventCount = diskErr;
            data.WheaErrorEventCount = whea;
            data.DisplayDriverResetCount = displayReset;
        }
        catch (Exception ex)
        {
            warnings.Add(new CollectionWarning { Category = "OS", FieldName = "EventLog:System", Reason = ex.Message });
        }

        try
        {
            int appCrash = 0;
            using var appLog = new EventLog("Application");
            int count = appLog.Entries.Count;
            for (int i = count - 1; i >= 0; i--)
            {
                EventLogEntry e = appLog.Entries[i];
                if (e.TimeGenerated < cutoff7) break;
                if ((e.InstanceId & 0xFFFF) == 1000 &&
                    e.EntryType == EventLogEntryType.Error &&
                    string.Equals(e.Source, "Application Error", StringComparison.OrdinalIgnoreCase))
                {
                    appCrash++;
                }
            }

            data.ApplicationCrashCount = appCrash;
        }
        catch (Exception ex)
        {
            warnings.Add(new CollectionWarning { Category = "OS", FieldName = "EventLog:Application", Reason = ex.Message });
        }
    }

    private void CollectSecurityTelemetry(HealthTelemetryData data, ILocalizer loc, IList<CollectionWarning> warnings)
    {
        // Defender
        WmiRow? mp = _wmi.Query(@"root\Microsoft\Windows\Defender", "SELECT RealTimeProtectionEnabled, AntivirusEnabled FROM MSFT_MpComputerStatus", "Security", "WindowsDefender", warnings, false).FirstOrDefault();
        if (mp is not null)
        {
            bool? rt = mp.GetBool("RealTimeProtectionEnabled");
            data.DefenderRealTimeEnabled = rt;
            data.DefenderReliability = rt.HasValue ? DataReliability.Verified : DataReliability.Unavailable;
            data.DefenderStatusText = rt.HasValue
                ? (rt.Value ? loc.Get("common.enabled") : loc.Get("common.disabled"))
                : loc.Get("common.unavailable");
        }
        else
        {
            data.DefenderReliability = DataReliability.Unavailable;
            data.DefenderStatusText = loc.Get("common.unavailable");
        }

        // Firewall profiles via Registry (read-only, works without admin)
        data.FirewallDomainEnabled = ReadFirewallProfileEnabled(@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\DomainProfile");
        data.FirewallPrivateEnabled = ReadFirewallProfileEnabled(@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\StandardProfile");
        data.FirewallPublicEnabled = ReadFirewallProfileEnabled(@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\PublicProfile");

        bool anyFw = data.FirewallDomainEnabled.HasValue || data.FirewallPrivateEnabled.HasValue || data.FirewallPublicEnabled.HasValue;
        data.FirewallReliability = anyFw ? DataReliability.Verified : DataReliability.Unavailable;

        string Fmt(bool? b) => b.HasValue ? (b.Value ? loc.Get("common.enabled") : loc.Get("common.disabled")) : loc.Get("common.unknown");
        data.FirewallSummaryText = $"{loc.Get("security.fw.domain")}: {Fmt(data.FirewallDomainEnabled)} | {loc.Get("security.fw.private")}: {Fmt(data.FirewallPrivateEnabled)} | {loc.Get("security.fw.public")}: {Fmt(data.FirewallPublicEnabled)}";

        // UAC EnableLUA
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System");
            object? val = key?.GetValue("EnableLUA");
            if (val is not null)
            {
                data.UacEnabled = Convert.ToInt32(val) == 1;
                data.UacReliability = DataReliability.Verified;
            }
        }
        catch
        {
            data.UacReliability = DataReliability.Unavailable;
        }
    }

    private static bool? ReadFirewallProfileEnabled(string subKey)
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(subKey);
            object? val = key?.GetValue("EnableFirewall");
            return val is null ? null : Convert.ToInt32(val) == 1;
        }
        catch
        {
            return null;
        }
    }

    private static void CollectNetworkDiagnostics(CoreInventoryData core, HealthTelemetryData data)
    {
        string? gw = core.NetworkAdapters
            .SelectMany(a => a.DefaultGateway.Split(',', StringSplitOptions.RemoveEmptyEntries))
            .Select(s => s.Trim())
            .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));

        if (!string.IsNullOrWhiteSpace(gw))
        {
            data.TestedGateway = gw;
            try
            {
                using var ping = new Ping();
                PingReply reply = ping.Send(gw, 1500);
                data.GatewayPingSuccess = reply.Status == IPStatus.Success;
                if (data.GatewayPingSuccess == true) data.GatewayPingMs = reply.RoundtripTime;
            }
            catch
            {
                data.GatewayPingSuccess = false;
            }
        }

        string? dns = core.NetworkAdapters
            .SelectMany(a => a.DnsServers.Split(',', StringSplitOptions.RemoveEmptyEntries))
            .Select(s => s.Trim())
            .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));

        if (!string.IsNullOrWhiteSpace(dns))
        {
            data.TestedDnsServer = dns;
            try
            {
                using var client = new TcpClient();
                Task connectTask = client.ConnectAsync(dns, 53);
                data.DnsTcp53Success = connectTask.Wait(1500) && client.Connected;
            }
            catch
            {
                data.DnsTcp53Success = false;
            }
        }
    }
}
