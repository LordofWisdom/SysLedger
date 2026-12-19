using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using ITDeviceReporting.Core.Interfaces;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;
using Microsoft.Win32;

namespace ITDeviceReporting.DataCollection;

public sealed class WindowsHealthTelemetryCollector : IHealthTelemetryCollector
{
    private const int DiagnosticWindowDays = 30;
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
        var data = new HealthTelemetryData
        {
            EventLogWindowDays = DiagnosticWindowDays
        };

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

        // 3. Pending Reboot checks (read-only registry: CBS, WU, UpdateExeVolatile, PendingFileRenameOperations)
        CheckPendingReboot(data);

        // 4. Windows Update & Patch Status (strictly local / offline: WMI QFE + Registry + offline WUA COM)
        CollectWindowsUpdateStatus(data, loc, warnings);

        // 5. Critical Services (read-only ServiceController + StartType from registry)
        CollectServices(data, warnings);

        ct.ThrowIfCancellationRequested();

        // 6. 30-Day Event Viewer Diagnostics (fast XPath EventLogReader, strictly filtered by provider + severity)
        CollectEventLogMetrics(data, loc, warnings);

        // 7. BSOD & Minidump Local Metadata Inspection (read-only, never uploaded)
        CollectCrashDumps(data, loc);

        // 8. Defender, Firewall, UAC
        CollectSecurityTelemetry(data, loc, warnings);

        ct.ThrowIfCancellationRequested();

        // 9. Network diagnostics (opt-in local LAN probe: Gateway Ping + DNS TCP 53)
        if (options.EnableNetworkProbe)
        {
            CollectNetworkDiagnostics(core, data);
        }
        else
        {
            data.NetworkProbeExecuted = false;
        }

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

        // Build optional Win32_DiskDrive DeviceNumber -> PNPDeviceID lookup to correlate MSStorageDriver_FailurePredictStatus accurately
        var pnpByDiskNum = new Dictionary<int, string>();
        if (smartRows.Count > 0)
        {
            IReadOnlyList<WmiRow> pnpDisks = _wmi.Query(@"root\cimv2", "SELECT Index, PNPDeviceID FROM Win32_DiskDrive", "Health", "DiskPnP", warnings, false);
            foreach (WmiRow pd in pnpDisks)
            {
                int? idx = pd.GetInt("Index");
                string pnp = pd.GetString("PNPDeviceID");
                if (idx.HasValue && !string.IsNullOrWhiteSpace(pnp))
                {
                    pnpByDiskNum[idx.Value] = pnp;
                }
            }
        }

        for (int i = 0; i < core.PhysicalDisks.Count; i++)
        {
            PhysicalDiskInfo disk = core.PhysicalDisks[i];
            WmiRow? smart = MatchSmartRowForDisk(disk, i, core.PhysicalDisks.Count, smartRows, pnpByDiskNum);
            WmiRow? rel = relRows.FirstOrDefault(r => disk.DeviceNumber.HasValue && r.GetString("DeviceId") == disk.DeviceNumber.Value.ToString(CultureInfo.InvariantCulture));
            if (rel is null && core.PhysicalDisks.Count == 1 && relRows.Count == 1)
            {
                rel = relRows[0];
            }

            bool? predictFail = smart?.GetBool("PredictFailure");
            int? temp = rel?.GetInt("Temperature");
            if (temp is <= 0 or >= 120) temp = null;
            int? wear = rel?.GetInt("Wear");
            long? readErr = rel?.GetLong("ReadErrorsTotal");
            long? writeErr = rel?.GetLong("WriteErrorsTotal");
            int? powerOn = rel?.GetInt("PowerOnHours");

            bool hasAnySmart = predictFail.HasValue || temp.HasValue || wear.HasValue || readErr.HasValue || writeErr.HasValue || powerOn.HasValue;
            DataReliability smartRel = hasAnySmart ? DataReliability.Verified : DataReliability.Unavailable;

            bool diskReportedUnhealthy =
                disk.HealthStatus.Equals("Unhealthy", StringComparison.OrdinalIgnoreCase) ||
                disk.HealthStatus.Equals("Warning", StringComparison.OrdinalIgnoreCase);
            bool countersIndicateStress = (temp is >= 70) || (wear is >= 90) || (readErr is > 0) || (writeErr is > 0);

            string smartText;
            if (predictFail == true)
            {
                smartText = loc.Get("common.smartFailed");
            }
            else if (hasAnySmart && (diskReportedUnhealthy || countersIndicateStress))
            {
                smartText = loc.Get("common.warning");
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

    private static WmiRow? MatchSmartRowForDisk(
        PhysicalDiskInfo disk,
        int index,
        int totalDisks,
        IReadOnlyList<WmiRow> smartRows,
        Dictionary<int, string> pnpByDiskNum)
    {
        if (smartRows.Count == 0) return null;

        if (disk.DeviceNumber.HasValue && pnpByDiskNum.TryGetValue(disk.DeviceNumber.Value, out string? pnpId) && !string.IsNullOrWhiteSpace(pnpId))
        {
            WmiRow? exactPnp = smartRows.FirstOrDefault(s =>
                s.GetString("InstanceName").StartsWith(pnpId, StringComparison.OrdinalIgnoreCase));
            if (exactPnp is not null) return exactPnp;
        }

        // Only fall back to positional matching when there is a 1-to-1 single-disk or equal-count mapping
        if (totalDisks == 1 && smartRows.Count == 1)
        {
            return smartRows[0];
        }

        return null;
    }

    private static void CheckPendingReboot(HealthTelemetryData data)
    {
        var info = new PendingRebootDetail();

        try
        {
            using RegistryKey? cbs = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
            if (cbs is not null)
            {
                info.ComponentBasedServicing = true;
                info.Reasons.Add("Component Based Servicing");
            }
        }
        catch { /* Isolated per registry indicator */ }

        try
        {
            using RegistryKey? wu = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
            if (wu is not null)
            {
                info.WindowsUpdate = true;
                info.Reasons.Add("Windows Update");
            }
        }
        catch { /* Isolated per registry indicator */ }

        try
        {
            using RegistryKey? updates = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Updates");
            object? volatileVal = updates?.GetValue("UpdateExeVolatile");
            if (volatileVal is not null && int.TryParse(volatileVal.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) && v != 0)
            {
                info.UpdateExeVolatile = true;
                info.Reasons.Add("Windows Updates (UpdateExeVolatile)");
            }
        }
        catch { /* Isolated per registry indicator */ }

        try
        {
            using RegistryKey? sm = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager");
            if (sm?.GetValue("PendingFileRenameOperations") is string[] pfr && pfr.Length > 0)
            {
                // Pairs of (source, target); count non-empty source entries transparently without falsely penalizing health score
                int pairCount = 0;
                for (int i = 0; i < pfr.Length; i += 2)
                {
                    if (!string.IsNullOrWhiteSpace(pfr[i])) pairCount++;
                }
                info.PendingFileRenameCount = pairCount;
            }
        }
        catch { /* Isolated per registry indicator */ }

        info.IsRebootPending = info.Reasons.Count > 0;
        data.PendingRebootInfo = info;
        data.PendingRebootReasons = [.. info.Reasons];
        data.PendingReboot = info.IsRebootPending;
    }

    private void CollectWindowsUpdateStatus(HealthTelemetryData data, ILocalizer loc, IList<CollectionWarning> warnings)
    {
        var wu = new WindowsUpdateStatusInfo();

        // 1. WMI Win32_QuickFixEngineering (installed KBs)
        IReadOnlyList<WmiRow> fixes = _wmi.Query(@"root\cimv2", "SELECT HotFixID, Description, InstalledOn FROM Win32_QuickFixEngineering", "OS", "WindowsUpdate", warnings, false);
        var parsedUpdates = new List<(DateTimeOffset? Date, InstalledUpdateInfo Info)>();
        DateTimeOffset? latestQfe = null;
        string latestId = string.Empty;

        foreach (WmiRow f in fixes)
        {
            string id = f.GetString("HotFixID");
            if (string.IsNullOrWhiteSpace(id)) continue;
            string desc = f.GetString("Description");
            string rawDate = f.GetString("InstalledOn");

            DateTimeOffset? dt = null;
            if (DateTimeOffset.TryParse(rawDate, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out DateTimeOffset parsed) ||
                DateTimeOffset.TryParse(rawDate, out parsed))
            {
                dt = parsed;
                if (!latestQfe.HasValue || parsed > latestQfe.Value)
                {
                    latestQfe = parsed;
                    latestId = id;
                }
            }

            parsedUpdates.Add((dt, new InstalledUpdateInfo
            {
                HotFixId = id,
                Description = desc,
                InstalledOn = dt.HasValue ? dt.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : string.Empty
            }));
        }

        wu.TotalInstalledKbCount = parsedUpdates.Count;
        wu.RecentInstalledUpdates = parsedUpdates
            .OrderByDescending(x => x.Date ?? DateTimeOffset.MinValue)
            .ThenByDescending(x => x.Info.HotFixId, StringComparer.OrdinalIgnoreCase)
            .Take(10)
            .Select(x => x.Info)
            .ToList();

        // 2. Local Registry: Last Detect & Last Install timestamps (read-only)
        wu.LastDetectionDate = ReadWuResultTimestamp(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\Results\Detect");
        DateTimeOffset? regInstallDate = ReadWuResultTimestamp(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\Results\Install");

        DateTimeOffset? bestSuccessDate = latestQfe;
        string bestSuccessTitle = latestId;
        if (regInstallDate.HasValue && (!bestSuccessDate.HasValue || regInstallDate.Value > bestSuccessDate.Value))
        {
            bestSuccessDate = regInstallDate;
            // Clear stale QFE KB ID so an older KB is never paired with an unrelated newer Auto Update timestamp
            bestSuccessTitle = string.Empty;
        }

        // 3. Offline Windows Update Agent COM (strictly Online = false — ZERO network traffic!)
        TryReadOfflineWuaMetadata(wu, ref bestSuccessDate, ref bestSuccessTitle);

        wu.LastSuccessfulUpdateDate = bestSuccessDate;
        wu.LastSuccessfulUpdateTitle = bestSuccessTitle;
        if (wu.LastDetectionDate.HasValue && wu.LastSuccessfulUpdateDate.HasValue)
        {
            int diffDays = Math.Max(0, (int)Math.Round(Math.Abs((wu.LastDetectionDate.Value - wu.LastSuccessfulUpdateDate.Value).TotalDays)));
            wu.DaysBetweenCheckAndInstall = diffDays;
        }

        wu.Reliability = bestSuccessDate.HasValue || wu.TotalInstalledKbCount > 0
            ? DataReliability.Verified
            : DataReliability.Unavailable;

        data.LastHotFixId = latestId;
        data.LastHotFixDate = bestSuccessDate;
        data.WindowsUpdateReliability = wu.Reliability;
        data.WindowsUpdateSummaryText = bestSuccessDate.HasValue
            ? (string.IsNullOrWhiteSpace(bestSuccessTitle)
                ? bestSuccessDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : $"{bestSuccessTitle} ({bestSuccessDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)})")
            : loc.Get("diag.undetected");
        wu.SummaryText = data.WindowsUpdateSummaryText;
        data.WindowsUpdateStatus = wu;
    }

    private static DateTimeOffset? ReadWuResultTimestamp(string subKey)
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(subKey);
            string? raw = key?.GetValue("LastSuccessTime") as string;
            if (string.IsNullOrWhiteSpace(raw)) return null;
            if (DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset dt))
            {
                return dt.ToLocalTime();
            }
        }
        catch
        {
            // Ignore restricted registry key
        }
        return null;
    }

    private static void TryReadOfflineWuaMetadata(
        WindowsUpdateStatusInfo wu,
        ref DateTimeOffset? bestSuccessDate,
        ref string bestSuccessTitle)
    {
        DateTimeOffset? localBestDate = bestSuccessDate;
        string localBestTitle = bestSuccessTitle;

        // Run offline WUA COM inspection with an explicit 6-second timeout so a hung wuauserv/SoftwareDistribution never stalls reporting
        Task wuaTask = Task.Run(() =>
        {
            object? sessionObj = null;
            object? searcherObj = null;
            object? historyObj = null;
            object? searchResultObj = null;
            object? updatesCollectionObj = null;
            try
            {
                Type? sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session", throwOnError: false);
                if (sessionType is null) return;

                sessionObj = Activator.CreateInstance(sessionType);
                if (sessionObj is null) return;
                dynamic session = sessionObj;

                searcherObj = session.CreateUpdateSearcher();
                if (searcherObj is null) return;
                dynamic searcher = searcherObj;
                // CRITICAL: Keep strictly offline so Windows Update NEVER hits the network!
                searcher.Online = false;

                // Read recent local update history (Installations only, excluding daily Defender signature definitions)
                try
                {
                    int totalHistory = searcher.GetTotalHistoryCount();
                    if (totalHistory > 0)
                    {
                        int take = Math.Min(totalHistory, 30);
                        historyObj = searcher.QueryHistory(0, take);
                        dynamic history = historyObj;
                        int histCount = Convert.ToInt32(history.Count);
                        for (int i = 0; i < histCount; i++)
                        {
                            object? entryObj = null;
                            try
                            {
                                entryObj = history.Item(i);
                                dynamic entry = entryObj;
                                int operation = Convert.ToInt32(entry.Operation);   // 1 = Installation, 2 = Uninstallation
                                int resultCode = Convert.ToInt32(entry.ResultCode); // 2 = Succeeded
                                if (operation != 1 || resultCode != 2) continue;

                                string title = Convert.ToString(entry.Title) ?? string.Empty;
                                // Skip daily Defender Antivirus definition updates so missing OS cumulative patches are not masked
                                if (title.Contains("Security Intelligence Update", StringComparison.OrdinalIgnoreCase) ||
                                    title.Contains("Definition Update for Microsoft Defender", StringComparison.OrdinalIgnoreCase) ||
                                    title.Contains("Definition Update for Windows Defender", StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }

                                DateTime dtUtc = DateTime.SpecifyKind(Convert.ToDateTime(entry.Date), DateTimeKind.Utc);
                                DateTimeOffset dto = new DateTimeOffset(dtUtc).ToLocalTime();
                                if (title.Length > 96) title = title[..93] + "...";

                                if (!localBestDate.HasValue || dto > localBestDate.Value)
                                {
                                    localBestDate = dto;
                                    if (!string.IsNullOrWhiteSpace(title)) localBestTitle = title;
                                }
                                break;
                            }
                            finally
                            {
                                SafeReleaseComObject(entryObj);
                            }
                        }
                    }
                }
                catch
                {
                    // Local WUA history may be unavailable on some LTSC/stripped editions
                }

                // Read offline cached pending updates (strictly Online = false)
                try
                {
                    searchResultObj = searcher.Search("IsInstalled=0 and Type='Software' and IsHidden=0");
                    dynamic searchResult = searchResultObj;
                    updatesCollectionObj = searchResult.Updates;
                    dynamic updatesCol = updatesCollectionObj;

                    int pendingCount = Convert.ToInt32(updatesCol.Count);
                    wu.PendingUpdateCount = pendingCount;
                    wu.PendingUpdatesReliability = DataReliability.Verified;
                    int limit = Math.Min(pendingCount, 8);
                    for (int i = 0; i < limit; i++)
                    {
                        object? itemObj = null;
                        try
                        {
                            itemObj = updatesCol.Item(i);
                            dynamic updItem = itemObj;
                            string title = Convert.ToString(updItem.Title) ?? string.Empty;
                            if (!string.IsNullOrWhiteSpace(title))
                            {
                                wu.PendingUpdateTitles.Add(title.Length > 100 ? title[..97] + "..." : title);
                            }
                        }
                        finally
                        {
                            SafeReleaseComObject(itemObj);
                        }
                    }
                }
                catch
                {
                    wu.PendingUpdatesReliability = DataReliability.Unavailable;
                }
            }
            catch
            {
                wu.PendingUpdatesReliability = DataReliability.Unavailable;
            }
            finally
            {
                SafeReleaseComObject(updatesCollectionObj);
                SafeReleaseComObject(searchResultObj);
                SafeReleaseComObject(historyObj);
                SafeReleaseComObject(searcherObj);
                SafeReleaseComObject(sessionObj);
            }
        });

        try
        {
            if (wuaTask.Wait(TimeSpan.FromSeconds(6)))
            {
                bestSuccessDate = localBestDate;
                bestSuccessTitle = localBestTitle;
            }
            else
            {
                wu.PendingUpdatesReliability = DataReliability.Unavailable;
            }
        }
        catch
        {
            wu.PendingUpdatesReliability = DataReliability.Unavailable;
        }
    }

    private static void SafeReleaseComObject(object? comObj)
    {
        if (comObj is null) return;
        try
        {
            if (Marshal.IsComObject(comObj))
            {
                Marshal.ReleaseComObject(comObj);
            }
        }
        catch
        {
            // Ignore COM cleanup errors
        }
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

    private static void CollectEventLogMetrics(HealthTelemetryData data, ILocalizer loc, IList<CollectionWarning> warnings)
    {
        long windowMs = (long)DiagnosticWindowDays * 24L * 60L * 60L * 1000L;

        // 1. System Log (30-day XPath queries: dedicated Level=1 Critical pass so noisy Level=2 errors never truncate BSOD/Kernel-Power,
        //    plus Level=2 and targeted Level=3 Warning storage/WHEA/display driver IDs that Windows logs as Warning)
        try
        {
            var shutdownTimestamps = new List<DateTime>();
            int criticalTotal = 0;
            int importantErrors = 0;
            int bsodCount = 0;
            int diskErr = 0;
            int whea = 0;
            int serviceCrash = 0;
            var serviceCrashByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int displayReset = 0;
            var recentEvents = new List<SystemEventRecord>();

            void ProcessSystemRecord(EventRecord rec)
            {
                byte level = rec.Level ?? 0; // 1=Critical, 2=Error, 3=Warning
                long id = rec.Id;
                string source = rec.ProviderName ?? string.Empty;
                DateTime ts = rec.TimeCreated ?? DateTime.Now;

                string? category = null;
                bool isCritical = level == 1;
                if (isCritical) criticalTotal++;

                // BSOD / BugCheck (Event 1001)
                if (id == 1001 && (source.Contains("BugCheck", StringComparison.OrdinalIgnoreCase) ||
                                   source.Contains("WER-SystemErrorReporting", StringComparison.OrdinalIgnoreCase)))
                {
                    bsodCount++;
                    category = loc.Get("diag.cat.bsod");
                    AddDeduplicatedTimestamp(shutdownTimestamps, ts);
                }
                // Unexpected Shutdown / Kernel-Power 41 / EventLog 6008
                else if ((id == 41 && source.Contains("Kernel-Power", StringComparison.OrdinalIgnoreCase)) ||
                         (id == 6008 && source.Equals("EventLog", StringComparison.OrdinalIgnoreCase)))
                {
                    category = loc.Get("diag.cat.unexpectedShutdown");
                    AddDeduplicatedTimestamp(shutdownTimestamps, ts);
                }
                // Disk / Storage / NTFS errors & warnings ONLY from genuine storage providers
                else if (id is 7 or 11 or 51 or 55 or 129 or 153 or 157 && StorageEventProviders.Contains(source))
                {
                    diskErr++;
                    category = loc.Get("diag.cat.storage");
                }
                // WHEA Hardware errors & corrected warnings
                else if (id is 17 or 18 or 19 or 20 or 47 && source.Contains("WHEA", StringComparison.OrdinalIgnoreCase))
                {
                    whea++;
                    category = loc.Get("diag.cat.hardware");
                }
                // Unexpected Windows service terminations only (Service Control Manager 7031 = terminated unexpectedly,
                // 7034 = terminated unexpectedly N times). 7023 ("terminated with an error") is excluded: healthy services
                // that stop with a non-zero exit code log it routinely, which inflated the crash count.
                else if (id is 7031 or 7034 && source.Equals("Service Control Manager", StringComparison.OrdinalIgnoreCase))
                {
                    serviceCrash++;
                    string svc = ReadServiceNameFromEvent(rec);
                    if (svc.Length > 0) serviceCrashByName[svc] = serviceCrashByName.GetValueOrDefault(svc) + 1;
                    category = loc.Get("diag.cat.serviceCrash");
                }
                // Display driver reset / TDR / GPU error
                else if ((id == 4101 && source.Equals("Display", StringComparison.OrdinalIgnoreCase)) ||
                         (id is 14 or 153 && DisplayDriverProviders.Contains(source) && level == 2))
                {
                    displayReset++;
                    category = loc.Get("diag.cat.displayDriver");
                }
                // Any other Critical (Level 1) System event
                else if (isCritical)
                {
                    category = loc.Get("diag.cat.criticalSystem");
                }

                if (category is not null)
                {
                    if (!isCritical) importantErrors++;

                    if (recentEvents.Count < 25)
                    {
                        string msg = SafeFormatEventMessage(rec);
                        recentEvents.Add(new SystemEventRecord
                        {
                            Timestamp = new DateTimeOffset(ts),
                            Level = isCritical ? loc.Get("diag.level.critical") : (level == 2 ? loc.Get("diag.level.error") : loc.Get("diag.level.warning")),
                            Source = source,
                            EventId = id,
                            Category = category,
                            MessageSummary = msg
                        });
                    }
                }
            }

            // Pass A: Strictly Level=1 Critical events across the full 30-day window (never truncated by noisy Level=2 events)
            string critXpath = $"*[System[Level=1 and TimeCreated[timediff(@SystemTime) <= {windowMs}]]]";
            var critQuery = new EventLogQuery("System", PathType.LogName, critXpath) { ReverseDirection = true };
            using (var critReader = new EventLogReader(critQuery))
            {
                int critScanned = 0;
                while (critScanned < 1000)
                {
                    using EventRecord? rec = critReader.ReadEvent();
                    if (rec is null) break;
                    critScanned++;
                    ProcessSystemRecord(rec);
                }
            }

            // Pass B: Level=2 Error + targeted Level=3 Warning IDs (Display 4101, Storage 51/129/153/157, WHEA 17/19/47)
            string errWarnXpath =
                $"*[System[(Level=2 or (Level=3 and (EventID=4101 or EventID=51 or EventID=129 or EventID=153 or EventID=157 or EventID=17 or EventID=19 or EventID=47))) and TimeCreated[timediff(@SystemTime) <= {windowMs}]]]";
            var errQuery = new EventLogQuery("System", PathType.LogName, errWarnXpath) { ReverseDirection = true };
            using (var errReader = new EventLogReader(errQuery))
            {
                int scanned = 0;
                while (scanned < 2500)
                {
                    using EventRecord? rec = errReader.ReadEvent();
                    if (rec is null) break;
                    scanned++;
                    ProcessSystemRecord(rec);
                }
            }

            recentEvents.Sort((a, b) => b.Timestamp.CompareTo(a.Timestamp));
            if (recentEvents.Count > 25)
            {
                recentEvents = recentEvents.Take(25).ToList();
            }

            data.CriticalEventCount30d = criticalTotal;
            data.ImportantErrorEventCount30d = importantErrors;
            data.KernelPowerOrBugCheckCount = shutdownTimestamps.Count;
            data.BsodEventCount = bsodCount;
            data.DiskErrorEventCount = diskErr;
            data.WheaErrorEventCount = whea;
            data.ServiceCrashEventCount = serviceCrash;
            data.ServiceCrashTopServices = serviceCrashByName
                .OrderByDescending(kv => kv.Value)
                .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
                .Take(3)
                .Select(kv => $"{kv.Key} (x{kv.Value})")
                .ToList();
            data.DisplayDriverResetCount = displayReset;
            data.RecentImportantEvents = recentEvents;
        }
        catch (Exception ex)
        {
            warnings.Add(new CollectionWarning { Category = "OS", FieldName = "EventLog:System", Reason = ex.Message });
        }

        // 2. Application Crash count (last 30 days, Application Error 1000)
        try
        {
            string appXpath = $"*[System[Provider[@Name='Application Error'] and EventID=1000 and Level=2 and TimeCreated[timediff(@SystemTime) <= {windowMs}]]]";
            var appQuery = new EventLogQuery("Application", PathType.LogName, appXpath)
            {
                ReverseDirection = true
            };

            int appCrash = 0;
            using var reader = new EventLogReader(appQuery);
            while (appCrash < 500)
            {
                using EventRecord? rec = reader.ReadEvent();
                if (rec is null) break;
                appCrash++;
            }

            data.ApplicationCrashCount = appCrash;
        }
        catch (Exception ex)
        {
            warnings.Add(new CollectionWarning { Category = "OS", FieldName = "EventLog:Application", Reason = ex.Message });
        }
    }

    private static string ReadServiceNameFromEvent(EventRecord rec)
    {
        try
        {
            string name = rec.Properties.Count > 0 ? rec.Properties[0]?.Value?.ToString() ?? string.Empty : string.Empty;
            name = name.Trim();
            return name.Length > 80 ? name[..80] : name;
        }
        catch (EventLogException)
        {
            return string.Empty;
        }
    }

    private static void AddDeduplicatedTimestamp(List<DateTime> list, DateTime ts)
    {
        if (!list.Any(t => Math.Abs((t - ts).TotalMinutes) <= 3.0))
        {
            list.Add(ts);
        }
    }

    private static string SafeFormatEventMessage(EventRecord rec)
    {
        try
        {
            string? raw = rec.FormatDescription();
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string single = string.Join(" ", raw.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
            return single.Length > 175 ? single[..172] + "..." : single;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static void CollectCrashDumps(HealthTelemetryData data, ILocalizer loc)
    {
        var summary = new CrashDumpSummary();
        DateTimeOffset cutoff30 = DateTimeOffset.Now.AddDays(-DiagnosticWindowDays);
        string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (string.IsNullOrWhiteSpace(winDir)) winDir = @"C:\Windows";

        string minidumpDir = Path.Combine(winDir, "Minidump");
        string memoryDmpPath = Path.Combine(winDir, "MEMORY.DMP");
        string unanalyzedNote = loc.Get("diag.dumpManualNote");

        try
        {
            summary.MinidumpFolderExists = Directory.Exists(minidumpDir);
            if (summary.MinidumpFolderExists)
            {
                var di = new DirectoryInfo(minidumpDir);
                FileInfo[] files = di.GetFiles("*.dmp", SearchOption.TopDirectoryOnly);
                Array.Sort(files, (a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));

                summary.TotalDumpCount = files.Length;
                foreach (FileInfo fi in files)
                {
                    DateTimeOffset ts = new DateTimeOffset(fi.LastWriteTimeUtc, TimeSpan.Zero).ToLocalTime();
                    bool within30 = ts >= cutoff30;
                    if (within30) summary.Last30DaysDumpCount++;
                    if (!summary.LatestDumpTime.HasValue || ts > summary.LatestDumpTime.Value)
                    {
                        summary.LatestDumpTime = ts;
                    }

                    if (summary.DumpFiles.Count < 12)
                    {
                        summary.DumpFiles.Add(new CrashDumpFileInfo
                        {
                            FileName = fi.Name,
                            Kind = "Minidump",
                            Timestamp = ts,
                            SizeMb = Math.Round(fi.Length / (1024.0 * 1024.0), 2),
                            WithinLast30Days = within30,
                            AnalysisNote = unanalyzedNote
                        });
                    }
                }
            }

            summary.MinidumpFolderAccessible = true;
            summary.Reliability = DataReliability.Verified;
        }
        catch (UnauthorizedAccessException)
        {
            summary.MinidumpFolderExists = true;
            summary.MinidumpFolderAccessible = false;
            summary.Reliability = DataReliability.Unavailable;
            summary.Note = loc.Get("diag.dumpAccessDenied");
        }
        catch
        {
            summary.MinidumpFolderAccessible = false;
            summary.Reliability = DataReliability.Unavailable;
        }

        // Check C:\Windows\MEMORY.DMP (metadata only)
        try
        {
            if (File.Exists(memoryDmpPath))
            {
                var fi = new FileInfo(memoryDmpPath);
                DateTimeOffset ts = new DateTimeOffset(fi.LastWriteTimeUtc, TimeSpan.Zero).ToLocalTime();
                bool within30 = ts >= cutoff30;
                // Deduplicate against Minidump from the same BSOD event (Windows Automatic Memory Dump writes both within seconds)
                bool pairedWithMinidump = summary.DumpFiles.Any(d => Math.Abs((d.Timestamp - ts).TotalMinutes) <= 5.0);

                summary.HasMemoryDmp = true;
                summary.MemoryDmpTime = ts;
                summary.MemoryDmpSizeMb = Math.Round(fi.Length / (1024.0 * 1024.0), 1);
                if (!pairedWithMinidump)
                {
                    summary.TotalDumpCount++;
                    if (within30) summary.Last30DaysDumpCount++;
                }

                if (!summary.LatestDumpTime.HasValue || ts > summary.LatestDumpTime.Value)
                {
                    summary.LatestDumpTime = ts;
                }

                summary.DumpFiles.Insert(0, new CrashDumpFileInfo
                {
                    FileName = fi.Name,
                    Kind = "Kernel/Full Dump",
                    Timestamp = ts,
                    SizeMb = summary.MemoryDmpSizeMb.Value,
                    WithinLast30Days = within30,
                    AnalysisNote = unanalyzedNote
                });
            }
        }
        catch
        {
            // Ignore restricted MEMORY.DMP
        }

        if (string.IsNullOrWhiteSpace(summary.Note) && (summary.TotalDumpCount > 0 || summary.HasMemoryDmp))
        {
            summary.Note = loc.Get("diag.dumpPrivacyNotice");
        }

        data.CrashDumps = summary;
    }

    private void CollectSecurityTelemetry(HealthTelemetryData data, ILocalizer loc, IList<CollectionWarning> warnings)
    {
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

        data.FirewallDomainEnabled = ReadFirewallProfileEnabled(@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\DomainProfile");
        data.FirewallPrivateEnabled = ReadFirewallProfileEnabled(@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\StandardProfile");
        data.FirewallPublicEnabled = ReadFirewallProfileEnabled(@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\PublicProfile");

        bool anyFw = data.FirewallDomainEnabled.HasValue || data.FirewallPrivateEnabled.HasValue || data.FirewallPublicEnabled.HasValue;
        data.FirewallReliability = anyFw ? DataReliability.Verified : DataReliability.Unavailable;

        string Fmt(bool? b) => b.HasValue ? (b.Value ? loc.Get("common.enabled") : loc.Get("common.disabled")) : loc.Get("common.unknown");
        data.FirewallSummaryText = $"{loc.Get("security.fw.domain")}: {Fmt(data.FirewallDomainEnabled)} | {loc.Get("security.fw.private")}: {Fmt(data.FirewallPrivateEnabled)} | {loc.Get("security.fw.public")}: {Fmt(data.FirewallPublicEnabled)}";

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
        data.NetworkProbeExecuted = true;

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
                using var cts = new CancellationTokenSource(1500);
                client.ConnectAsync(dns, 53, cts.Token).AsTask().GetAwaiter().GetResult();
                data.DnsTcp53Success = client.Connected;
            }
            catch
            {
                data.DnsTcp53Success = false;
            }
        }
    }
}
