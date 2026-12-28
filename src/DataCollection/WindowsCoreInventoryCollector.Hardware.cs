using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using ITDeviceReporting.Core.Interfaces;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;
using Microsoft.Win32;

namespace ITDeviceReporting.DataCollection;

public sealed partial class WindowsCoreInventoryCollector
{
    private void CollectGpus(CoreInventoryData data, ILocalizer loc, IList<CollectionWarning> warnings)
    {
        IReadOnlyList<WmiRow> gpuRows = _wmi.Query(
            @"root\cimv2",
            "SELECT Name, AdapterRAM, DriverVersion, DriverDate, Status, PNPDeviceID, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate FROM Win32_VideoController",
            "Hardware",
            "GPU",
            warnings);

        List<NvidiaSmiRow> nvRows = QueryNvidiaSmi();
        var usedNvIndices = new HashSet<int>();
        var gpuStrings = new List<string>();

        foreach (WmiRow g in gpuRows)
        {
            string name = g.GetString("Name");
            if (string.IsNullOrWhiteSpace(name)) continue;

            string pnpId = g.GetString("PNPDeviceID");
            long vramBytes = ReadRegistryGpuVramBytes(name, pnpId);
            if (vramBytes <= 0)
            {
                ulong wmiRam = g.GetULong("AdapterRAM") ?? 0;
                // Win32_VideoController.AdapterRAM is 32-bit unsigned and caps at ~4 GiB (4293918720).
                // Only accept it if registry 64-bit value wasn't available.
                vramBytes = (long)wmiRam;
            }

            double? vramGb = vramBytes > 0 ? Math.Round(vramBytes / (1024.0 * 1024.0 * 1024.0), 1) : null;
            DateTimeOffset? drvDt = g.GetDmtfDate("DriverDate");
            string wddmVersion = g.GetString("DriverVersion");

            var gpu = new GpuInfo
            {
                Name = name,
                DriverVersion = wddmVersion,
                WddmDriverVersion = wddmVersion,
                DriverDate = drvDt.HasValue ? drvDt.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : string.Empty,
                PnpDeviceId = pnpId,
                VramGb = vramGb,
                Status = g.GetString("Status"),
                Reliability = DataReliability.Verified
            };

            // Match NVIDIA GPU cleanly without cross-assigning to an iGPU or reusing an already-matched row
            if (name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
            {
                for (int idx = 0; idx < nvRows.Count; idx++)
                {
                    if (usedNvIndices.Contains(idx)) continue;
                    NvidiaSmiRow nv = nvRows[idx];
                    if (name.Contains(nv.Name, StringComparison.OrdinalIgnoreCase) ||
                        nv.Name.Contains(name, StringComparison.OrdinalIgnoreCase))
                    {
                        usedNvIndices.Add(idx);
                        if (nv.VramMb is > 0) gpu.VramGb = Math.Round(nv.VramMb.Value / 1024.0, 1);
                        if (nv.VramUsedMb is >= 0) gpu.VramUsedGb = Math.Round(nv.VramUsedMb.Value / 1024.0, 2);
                        // Guard against invalid/zero sensor readings
                        if (nv.TempC is > 0 and < 130) gpu.TemperatureC = nv.TempC;
                        if (nv.UtilPercent is >= 0 and <= 100) gpu.UtilizationPercent = nv.UtilPercent;
                        if (!string.IsNullOrWhiteSpace(nv.DriverVersion)) gpu.DriverVersion = nv.DriverVersion;
                        break;
                    }
                }
            }

            data.Gpus.Add(gpu);

            string vramTxt = gpu.VramGb.HasValue ? $" ({gpu.VramGb:0.#} GB VRAM)" : string.Empty;
            string drvTxt = string.IsNullOrWhiteSpace(gpu.DriverVersion) ? string.Empty : $" | {gpu.DriverVersion}";
            string tempTxt = gpu.TemperatureC.HasValue ? $" | {gpu.TemperatureC} °C" : string.Empty;
            gpuStrings.Add($"{gpu.Name}{vramTxt}{drvTxt}{tempTxt}");
        }

        data.GpuSummary = gpuStrings.Count > 0 ? string.Join(" | ", gpuStrings) : loc.Get("common.unavailable");
        data.FieldReliabilities["gpu"] = data.Gpus.Count > 0 ? DataReliability.Verified : DataReliability.Unavailable;
    }

    private sealed record NvidiaSmiRow(string Name, double? VramMb, double? VramUsedMb, int? TempC, int? UtilPercent, string DriverVersion);

    private static List<NvidiaSmiRow> QueryNvidiaSmi()
    {
        var result = new List<NvidiaSmiRow>();
        string sysExe = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
        string pfExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "NVSMI", "nvidia-smi.exe");
        string? exe = PathSecurity.IsTrustedProtectedExecutable(sysExe) ? sysExe
            : (PathSecurity.IsTrustedProtectedExecutable(pfExe) ? pfExe : null);
        if (exe is null)
        {
            return result;
        }

        ProcessRunResult run = SafeProcessRunner.TryRunProtectedExecutable(
            exe,
            [
                "--query-gpu=name,memory.total,memory.used,temperature.gpu,utilization.gpu,driver_version",
                "--format=csv,noheader,nounits"
            ],
            timeoutMs: 3000);

        if (!run.Succeeded || string.IsNullOrWhiteSpace(run.StdOut))
        {
            return result;
        }

        try
        {
            foreach (string line in run.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = line.Split(',').Select(s => s.Trim()).ToArray();
                if (parts.Length >= 6 && !string.IsNullOrWhiteSpace(parts[0]))
                {
                    double? vt = double.TryParse(parts[1], NumberStyles.Any, CultureInfo.InvariantCulture, out double vtVal) ? vtVal : null;
                    double? vu = double.TryParse(parts[2], NumberStyles.Any, CultureInfo.InvariantCulture, out double vuVal) ? vuVal : null;
                    // Modern NVIDIA drivers (e.g. R620+/RTX 50-series) may emit decimal temperatures like "49.09"
                    int? tc = double.TryParse(parts[3], NumberStyles.Any, CultureInfo.InvariantCulture, out double tcVal) && tcVal > 0 && tcVal < 130
                        ? (int)Math.Round(tcVal)
                        : null;
                    int? ut = double.TryParse(parts[4], NumberStyles.Any, CultureInfo.InvariantCulture, out double utVal) && utVal >= 0 && utVal <= 100
                        ? (int)Math.Round(utVal)
                        : null;

                    result.Add(new NvidiaSmiRow(parts[0], vt, vu, tc, ut, parts[5]));
                }
            }
        }
        catch
        {
            // Optional NVIDIA telemetry
        }

        return result;
    }

    private static long ReadRegistryGpuVramBytes(string gpuName, string pnpDeviceId)
    {
        try
        {
            using RegistryKey? baseKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (baseKey is null) return 0;

            string pciHardwarePrefix = ExtractPciVenDev(pnpDeviceId);
            long fallbackByName = 0;

            foreach (string sub in baseKey.GetSubKeyNames())
            {
                if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;
                using RegistryKey? sk = baseKey.OpenSubKey(sub);
                if (sk is null) continue;

                long bytes = ExtractQwMemoryBytes(sk);
                if (bytes <= 0) continue;

                // First priority: exact PCI VEN/DEV hardware match
                string matchId = sk.GetValue("MatchingDeviceId")?.ToString()?.Trim() ?? string.Empty;
                if (!string.IsNullOrEmpty(pciHardwarePrefix) &&
                    !string.IsNullOrEmpty(matchId) &&
                    matchId.Contains(pciHardwarePrefix, StringComparison.OrdinalIgnoreCase))
                {
                    return bytes;
                }

                // Second priority: DriverDesc name match
                string desc = sk.GetValue("DriverDesc")?.ToString()?.Trim() ?? string.Empty;
                if (fallbackByName == 0 && !string.IsNullOrEmpty(desc) &&
                    (gpuName.Equals(desc, StringComparison.OrdinalIgnoreCase) ||
                     gpuName.Contains(desc, StringComparison.OrdinalIgnoreCase)))
                {
                    fallbackByName = bytes;
                }
            }

            return fallbackByName;
        }
        catch
        {
            return 0;
        }
    }

    private static string ExtractPciVenDev(string pnpDeviceId)
    {
        if (string.IsNullOrWhiteSpace(pnpDeviceId)) return string.Empty;
        Match m = PciVenDevRegex().Match(pnpDeviceId);
        return m.Success ? m.Value : string.Empty;
    }

    private static long ExtractQwMemoryBytes(RegistryKey sk)
    {
        object? qw = sk.GetValue("HardwareInformation.qwMemorySize");
        if (qw is long l && l > 0) return l;
        if (qw is ulong ul && ul > 0) return (long)ul;
        if (qw is byte[] qwBytes && qwBytes.Length >= 8)
        {
            long val = (long)BitConverter.ToUInt64(qwBytes, 0);
            if (val > 0) return val;
        }

        object? mem = sk.GetValue("HardwareInformation.MemorySize");
        if (mem is int mi && mi != 0) return unchecked((uint)mi);
        if (mem is byte[] bytes)
        {
            if (bytes.Length >= 8) return (long)BitConverter.ToUInt64(bytes, 0);
            if (bytes.Length >= 4) return BitConverter.ToUInt32(bytes, 0);
        }

        return 0;
    }

    private void CollectBattery(CoreInventoryData data, ILocalizer loc, IList<CollectionWarning> warnings)
    {
        WmiRow? bat = _wmi.Query(@"root\cimv2", "SELECT Name, EstimatedChargeRemaining, BatteryStatus FROM Win32_Battery", "Hardware", "Battery", warnings, false).FirstOrDefault();
        if (bat is null)
        {
            data.BatterySummary = loc.Get("common.noneDesktop");
            return;
        }

        WmiRow? staticData = _wmi.Query(@"root\wmi", "SELECT DesignedCapacity FROM BatteryStaticData", "Hardware", "BatteryDesignCapacity", warnings, false).FirstOrDefault();
        WmiRow? fullData = _wmi.Query(@"root\wmi", "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity", "Hardware", "BatteryFullCapacity", warnings, false).FirstOrDefault();
        WmiRow? cycleData = _wmi.Query(@"root\wmi", "SELECT CycleCount FROM BatteryCycleCount", "Hardware", "BatteryCycleCount", warnings, false).FirstOrDefault();
        WmiRow? batStatusWmi = _wmi.Query(@"root\wmi", "SELECT PowerOnline FROM BatteryStatus", "Hardware", "BatteryPowerStatus", warnings, false).FirstOrDefault();

        int? designCap = staticData?.GetInt("DesignedCapacity");
        int? fullCap = fullData?.GetInt("FullChargedCapacity");
        int? cycles = cycleData?.GetInt("CycleCount");
        int? chargePct = bat.GetInt("EstimatedChargeRemaining");
        int? win32Status = bat.GetInt("BatteryStatus");
        bool? powerOnline = batStatusWmi?.GetBool("PowerOnline");

        // Treat 0 cycle count as unreported (OEM firmware commonly leaves CycleCount = 0)
        if (cycles is <= 0) cycles = null;
        if (chargePct is < 0 or > 100) chargePct = null;

        string statusLabel = string.Empty;
        if (powerOnline == true || win32Status is 2 or 6 or 7 or 8 or 9)
        {
            statusLabel = loc.Get("common.acOnline");
        }
        else if (powerOnline == false || win32Status == 1)
        {
            statusLabel = loc.Get("common.onBattery");
        }

        var info = new BatteryInfo
        {
            Name = HardwareValueValidator.CleanOrEmpty(bat.GetString("Name")),
            Status = statusLabel,
            ChargePercent = chargePct,
            DesignCapacityMwh = designCap is > 0 ? designCap : null,
            FullChargeCapacityMwh = fullCap is > 0 ? fullCap : null,
            CycleCount = cycles
        };

        data.Battery = info;
        var parts = new List<string>();
        if (info.ChargePercent.HasValue)
        {
            parts.Add(loc.LanguageCode == "tr-TR" ? $"%{info.ChargePercent}" : $"{info.ChargePercent}%");
        }

        if (!string.IsNullOrEmpty(info.Status))
        {
            parts.Add(info.Status);
        }

        if (info.HealthPercent.HasValue)
        {
            parts.Add(loc.LanguageCode == "tr-TR" ? $"Sağlık: %{info.HealthPercent:0.#}" : $"Health: {info.HealthPercent:0.#}%");
        }

        if (info.CycleCount is > 0)
        {
            parts.Add(loc.LanguageCode == "tr-TR" ? $"Döngü: {info.CycleCount}" : $"Cycles: {info.CycleCount}");
        }

        data.BatterySummary = parts.Count > 0 ? string.Join(" | ", parts) : (string.IsNullOrEmpty(info.Name) ? loc.Get("common.unavailable") : info.Name);
        data.FieldReliabilities["battery"] = info.HealthPercent.HasValue ? DataReliability.Verified : DataReliability.Supported;
    }

    private void CollectStorage(CoreInventoryData data, ILocalizer loc, IList<CollectionWarning> warnings)
    {
        IReadOnlyList<WmiRow> msftDisks = _wmi.Query(
            @"root\Microsoft\Windows\Storage",
            "SELECT FriendlyName, Manufacturer, Model, MediaType, BusType, Size, SerialNumber, HealthStatus, OperationalStatus, DeviceId, FirmwareVersion FROM MSFT_PhysicalDisk",
            "Hardware",
            "PhysicalDisks",
            warnings,
            false);

        var diskLabels = new List<string>();

        if (msftDisks.Count > 0)
        {
            // A query of its own: on a Windows version without this field it fails, and the disks above are still listed.
            Dictionary<string, string> adapterSerials = _wmi.Query(
                    @"root\Microsoft\Windows\Storage",
                    "SELECT DeviceId, AdapterSerialNumber FROM MSFT_PhysicalDisk",
                    "Hardware",
                    "DiskAdapterSerials",
                    warnings,
                    false)
                .GroupBy(r => r.GetString("DeviceId"))
                .ToDictionary(g => g.Key, g => g.First().GetString("AdapterSerialNumber"));

            foreach (WmiRow d in msftDisks)
            {
                double sizeGb = Math.Round((d.GetULong("Size") ?? 0) / (1024.0 * 1024.0 * 1024.0), 1);
                string media = MapMediaType(d.GetInt("MediaType") ?? 0);
                string bus = MapBusType(d.GetInt("BusType") ?? 0);
                string health = DiskHealthRules.FromStorageCode(d.GetInt("HealthStatus"));
                string model = HardwareValueValidator.CleanOrEmpty(d.GetString("FriendlyName"));
                if (string.IsNullOrEmpty(model)) model = HardwareValueValidator.CleanOrEmpty(d.GetString("Model"));

                string rawMfg = d.GetString("Manufacturer");
                string mfg = HardwareValueValidator.IsGenericDriverManufacturer(rawMfg)
                    ? string.Empty
                    : HardwareValueValidator.CleanOrEmpty(rawMfg);
                if (string.IsNullOrEmpty(mfg))
                {
                    mfg = HardwareValueValidator.InferVerifiedDiskVendor(model);
                }

                string serial = HardwareValueValidator.ResolveDiskSerial(
                    bus, d.GetString("SerialNumber"), adapterSerials.GetValueOrDefault(d.GetString("DeviceId")));

                var disk = new PhysicalDiskInfo
                {
                    Model = string.IsNullOrEmpty(model) ? loc.Get("common.unknown") : model,
                    Manufacturer = string.IsNullOrEmpty(mfg) ? loc.Get("common.unverified") : mfg,
                    MediaType = media,
                    BusType = bus,
                    SizeGb = sizeGb,
                    SerialNumber = string.IsNullOrEmpty(serial) ? loc.Get("common.serialNotProvided") : serial,
                    FirmwareVersion = HardwareValueValidator.CleanOrEmpty(d.GetString("FirmwareVersion")),
                    HealthStatus = health,
                    OperationalStatus = DiskHealthRules.OperationalText((d.GetRaw("OperationalStatus") as Array)?.Cast<object>().Select(code => Convert.ToInt32(code, CultureInfo.InvariantCulture)) ?? []),
                    DeviceNumber = int.TryParse(d.GetString("DeviceId"), out int dn) ? dn : null,
                    Reliability = DataReliability.Verified
                };
                data.PhysicalDisks.Add(disk);
                diskLabels.Add($"{disk.Model} ({sizeGb:0.#} GB, {media}/{bus})");
            }
        }
        else
        {
            IReadOnlyList<WmiRow> win32Disks = _wmi.Query(
                @"root\cimv2",
                "SELECT Model, Manufacturer, InterfaceType, Size, SerialNumber, Status, Index, FirmwareRevision FROM Win32_DiskDrive",
                "Hardware",
                "Win32_DiskDrive",
                warnings);

            foreach (WmiRow d in win32Disks)
            {
                double sizeGb = Math.Round((d.GetULong("Size") ?? 0) / (1024.0 * 1024.0 * 1024.0), 1);
                string model = HardwareValueValidator.CleanOrEmpty(d.GetString("Model"));
                string rawMfg = d.GetString("Manufacturer");
                string mfg = HardwareValueValidator.IsGenericDriverManufacturer(rawMfg)
                    ? HardwareValueValidator.InferVerifiedDiskVendor(model)
                    : HardwareValueValidator.CleanOrEmpty(rawMfg);
                string serial = HardwareValueValidator.CleanOrEmpty(d.GetString("SerialNumber"));

                var disk = new PhysicalDiskInfo
                {
                    Model = string.IsNullOrEmpty(model) ? loc.Get("common.unknown") : model,
                    Manufacturer = string.IsNullOrEmpty(mfg) ? loc.Get("common.unverified") : mfg,
                    MediaType = "Disk",
                    BusType = d.GetString("InterfaceType"),
                    SizeGb = sizeGb,
                    SerialNumber = string.IsNullOrEmpty(serial) ? loc.Get("common.serialNotProvided") : serial,
                    FirmwareVersion = HardwareValueValidator.CleanOrEmpty(d.GetString("FirmwareRevision")),
                    HealthStatus = DiskHealthRules.FromWin32Status(d.GetString("Status")),
                    DeviceNumber = d.GetInt("Index"),
                    Reliability = DataReliability.Supported
                };
                data.PhysicalDisks.Add(disk);
                diskLabels.Add($"{disk.Model} ({sizeGb:0.#} GB)");
            }
        }

        data.StorageSummary = diskLabels.Count > 0 ? string.Join(" | ", diskLabels) : loc.Get("common.unavailable");
        data.FieldReliabilities["storage"] = data.PhysicalDisks.Count > 0 ? DataReliability.Verified : DataReliability.Unavailable;

        // Collect real physical partition drive letters + DiskNumber via MSFT_Partition in a single query
        // so virtual cloud drives are excluded and the OS (C:) physical disk is accurately identified.
        var physicalDriveLetters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int? systemDiskNumber = null;
        IReadOnlyList<WmiRow> partitions = _wmi.Query(
            @"root\Microsoft\Windows\Storage",
            "SELECT DiskNumber, DriveLetter FROM MSFT_Partition",
            "Hardware",
            "Partitions",
            warnings,
            false);

        foreach (WmiRow part in partitions)
        {
            object? rawLetter = part.GetRaw("DriveLetter");
            char letter = rawLetter switch
            {
                char ch => ch,
                ushort u when u is >= 'A' and <= 'Z' or >= 'a' and <= 'z' => (char)u,
                string s when s.Length > 0 => s[0],
                _ => '\0'
            };

            if (char.IsLetter(letter))
            {
                string driveId = $"{char.ToUpperInvariant(letter)}:";
                physicalDriveLetters.Add(driveId);
                if (driveId.Equals("C:", StringComparison.OrdinalIgnoreCase))
                {
                    int? diskNum = part.GetInt("DiskNumber");
                    if (diskNum.HasValue)
                    {
                        systemDiskNumber = diskNum.Value;
                    }
                }
            }
        }

        if (systemDiskNumber.HasValue)
        {
            foreach (PhysicalDiskInfo disk in data.PhysicalDisks)
            {
                if (disk.DeviceNumber == systemDiskNumber.Value)
                {
                    disk.IsSystemDisk = true;
                    break;
                }
            }
        }

        IReadOnlyList<WmiRow> logicals = _wmi.Query(@"root\cimv2", "SELECT DeviceID, VolumeName, FileSystem, Size, FreeSpace FROM Win32_LogicalDisk WHERE DriveType = 3", "Hardware", "LogicalDisks", warnings);
        foreach (WmiRow l in logicals)
        {
            string driveId = l.GetString("DeviceID");
            ulong sizeBytes = l.GetULong("Size") ?? 0;
            string fs = l.GetString("FileSystem");

            // Exclude empty/unmounted/virtual volumes with 0 size or no file system
            if (string.IsNullOrWhiteSpace(driveId) || sizeBytes == 0 || string.IsNullOrWhiteSpace(fs))
            {
                continue;
            }

            // If MSFT_Partition succeeded, restrict fixed disks strictly to real disk-backed partitions
            if (physicalDriveLetters.Count > 0 && !physicalDriveLetters.Contains(driveId))
            {
                continue;
            }

            double totalGb = Math.Round(sizeBytes / (1024.0 * 1024.0 * 1024.0), 1);
            double freeGb = Math.Round((l.GetULong("FreeSpace") ?? 0) / (1024.0 * 1024.0 * 1024.0), 1);
            data.LogicalDisks.Add(new LogicalDiskInfo
            {
                DriveLetter = driveId,
                VolumeName = l.GetString("VolumeName"),
                FileSystem = fs,
                TotalGb = totalGb,
                FreeGb = freeGb
            });
        }

        LogicalDiskInfo? cDrive = data.LogicalDisks.FirstOrDefault(x => x.DriveLetter.Equals("C:", StringComparison.OrdinalIgnoreCase));
        data.SystemDriveSummary = cDrive is not null
            ? (loc.LanguageCode == "tr-TR"
                ? $"{cDrive.FreeGb:0.#} GB boş / {cDrive.TotalGb:0.#} GB toplam (%{cDrive.FreePercent:0.#} boş)"
                : $"{cDrive.FreeGb:0.#} GB free / {cDrive.TotalGb:0.#} GB total ({cDrive.FreePercent:0.#}% free)")
            : loc.Get("common.unavailable");
    }

    private void CollectCoreMonitorSummary(CoreInventoryData data, ILocalizer loc, IList<CollectionWarning> warnings)
    {
        IReadOnlyList<WmiRow> mons = _wmi.Query(@"root\wmi", "SELECT InstanceName, ManufacturerName, UserFriendlyName, ProductCodeID, SerialNumberID FROM WmiMonitorID", "Hardware", "Monitors", warnings, false);
        var list = new List<string>();
        foreach (WmiRow m in mons)
        {
            string mfg = EdidHelper.DecodeUInt16String(m.GetRaw("ManufacturerName"));
            string name = EdidHelper.DecodeUInt16String(m.GetRaw("UserFriendlyName"));
            string product = EdidHelper.DecodeUInt16String(m.GetRaw("ProductCodeID"));
            string sn = EdidHelper.DecodeUInt16String(m.GetRaw("SerialNumberID"));
            string vendor = EdidHelper.ResolveVendorName(mfg);

            string modelPart = !string.IsNullOrWhiteSpace(name) ? name : product;
            string label;
            if (!string.IsNullOrWhiteSpace(vendor) && !string.IsNullOrWhiteSpace(modelPart))
            {
                // Avoid duplicate vendor prefix such as "LG LG FULL HD"
                label = modelPart.StartsWith(vendor, StringComparison.OrdinalIgnoreCase)
                    ? modelPart
                    : $"{vendor} {modelPart}";
            }
            else
            {
                label = !string.IsNullOrWhiteSpace(modelPart) ? modelPart : vendor;
            }

            if (!string.IsNullOrWhiteSpace(sn) && !HardwareValueValidator.IsOemPlaceholder(sn))
            {
                label += $" (SN: {sn})";
            }

            if (!string.IsNullOrWhiteSpace(label)) list.Add(label);
        }

        data.MonitorsSummary = list.Count > 0 ? string.Join(" | ", list) : loc.Get("common.unavailable");

        // Collect real per-display active resolutions via User32 EnumDisplayDevices + EnumDisplaySettings
        List<ActiveDisplayMode> activeDisplays = Win32HardwareNative.EnumerateActiveDisplays();
        var resList = new List<string>();
        foreach (ActiveDisplayMode disp in activeDisplays)
        {
            string modeStr = disp.RefreshRateHz > 0
                ? $"{disp.Width} x {disp.Height} @ {disp.RefreshRateHz} Hz"
                : $"{disp.Width} x {disp.Height}";
            resList.Add(modeStr);
        }

        if (resList.Count == 0)
        {
            // Fallback only if EnumDisplayDevices returned nothing (e.g. headless session)
            IReadOnlyList<WmiRow> gpus = _wmi.Query(@"root\cimv2", "SELECT CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate FROM Win32_VideoController", "Hardware", "GPU", warnings, false);
            foreach (WmiRow g in gpus)
            {
                int? h = g.GetInt("CurrentHorizontalResolution");
                int? v = g.GetInt("CurrentVerticalResolution");
                int? hz = g.GetInt("CurrentRefreshRate");
                if (h is > 0 && v is > 0)
                {
                    string r = hz is > 0 ? $"{h} x {v} @ {hz} Hz" : $"{h} x {v}";
                    if (!resList.Contains(r, StringComparer.OrdinalIgnoreCase)) resList.Add(r);
                }
            }
        }

        data.ResolutionSummary = resList.Count > 0 ? string.Join(" | ", resList) : loc.Get("common.unavailable");
    }

}
