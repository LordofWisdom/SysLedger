using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using ITDeviceReporting.Core.Interfaces;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using Microsoft.Win32;

namespace ITDeviceReporting.DataCollection;

public sealed partial class WindowsCoreInventoryCollector : ICoreInventoryCollector
{
    private readonly WmiClient _wmi;

    public WindowsCoreInventoryCollector(WmiClient wmi)
    {
        _wmi = wmi;
    }

    public Task<CoreInventoryData> CollectAsync(
        ReportOptions options,
        ILocalizer localizer,
        IList<CollectionWarning> warnings,
        CancellationToken cancellationToken)
    {
        return Task.Run(() => CollectInternal(options, localizer, warnings, cancellationToken), cancellationToken);
    }

    private CoreInventoryData CollectInternal(
        ReportOptions options,
        ILocalizer loc,
        IList<CollectionWarning> warnings,
        CancellationToken ct)
    {
        var data = new CoreInventoryData
        {
            ComputerName = string.IsNullOrWhiteSpace(options.ComputerName) ? Environment.MachineName : options.ComputerName,
            ActiveUser = string.IsNullOrWhiteSpace(options.TargetUser) ? ElevationHelper.GetCurrentUserDisplay() : options.TargetUser
        };

        ct.ThrowIfCancellationRequested();

        // 1. ComputerSystem, ComputerSystemProduct, BIOS, BaseBoard, Chassis
        WmiRow? cs = _wmi.Query(@"root\cimv2", "SELECT Manufacturer, Model, SystemSKUNumber, TotalPhysicalMemory, PartOfDomain, Domain FROM Win32_ComputerSystem", "Device", "ComputerSystem", warnings).FirstOrDefault();
        WmiRow? csp = _wmi.Query(@"root\cimv2", "SELECT Vendor, Name, IdentifyingNumber, UUID FROM Win32_ComputerSystemProduct", "Device", "ComputerSystemProduct", warnings, false).FirstOrDefault();
        WmiRow? bios = _wmi.Query(@"root\cimv2", "SELECT Manufacturer, SerialNumber, SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS", "Device", "BIOS", warnings).FirstOrDefault();
        WmiRow? bb = _wmi.Query(@"root\cimv2", "SELECT Manufacturer, Product, SerialNumber FROM Win32_BaseBoard", "Device", "Motherboard", warnings).FirstOrDefault();
        WmiRow? enc = _wmi.Query(@"root\cimv2", "SELECT ChassisTypes, SerialNumber FROM Win32_SystemEnclosure", "Device", "Chassis", warnings, false).FirstOrDefault();

        string rawMfg = cs?.GetString("Manufacturer") ?? string.Empty;
        string rawModel = cs?.GetString("Model") ?? string.Empty;
        string rawBiosVer = bios?.GetString("SMBIOSBIOSVersion") ?? string.Empty;

        data.Manufacturer = HardwareValueValidator.CleanOrEmpty(rawMfg);
        data.Model = HardwareValueValidator.CleanOrEmpty(rawModel);
        data.SystemSku = HardwareValueValidator.CleanOrEmpty(cs?.GetString("SystemSKUNumber"));

        // Multi-source hardware serial verification across BIOS/SMBIOS, ComputerSystemProduct, Enclosure, and BaseBoard
        var serialReadings = new List<SerialSourceReading>
        {
            new()
            {
                Source = "Win32_BIOS",
                RawValue = bios?.GetString("SerialNumber") ?? string.Empty,
                QuerySucceeded = bios is not null,
                IsPrimarySystemSource = true
            },
            new()
            {
                Source = "Win32_ComputerSystemProduct",
                RawValue = csp?.GetString("IdentifyingNumber") ?? string.Empty,
                QuerySucceeded = csp is not null,
                IsPrimarySystemSource = true
            },
            new()
            {
                Source = "Win32_SystemEnclosure",
                RawValue = enc?.GetString("SerialNumber") ?? string.Empty,
                QuerySucceeded = enc is not null,
                IsPrimarySystemSource = true
            },
            new()
            {
                Source = "Win32_BaseBoard",
                RawValue = bb?.GetString("SerialNumber") ?? string.Empty,
                QuerySucceeded = bb is not null,
                IsPrimarySystemSource = false
            }
        };

        data.SerialVerification = SerialNumberVerifier.Verify(serialReadings);
        data.SerialNumber = data.SerialVerification.ResolvedSerial;
        if (data.SerialVerification.Status == SerialVerificationStatus.Conflicting)
        {
            warnings.Add(new CollectionWarning
            {
                Category = "Device",
                FieldName = "SerialNumber",
                Reason = $"Conflicting SMBIOS serial numbers detected: {data.SerialVerification.ConflictSummary}"
            });
        }

        string rawUuid = csp?.GetString("UUID") ?? string.Empty;
        data.SystemUuid = HardwareValueValidator.CleanOrEmpty(rawUuid);

        string bbMfg = HardwareValueValidator.CleanOrEmpty(bb?.GetString("Manufacturer"));
        string bbProd = HardwareValueValidator.CleanOrEmpty(bb?.GetString("Product"));
        data.Motherboard = $"{bbMfg} {bbProd}".Trim();

        data.BiosManufacturer = HardwareValueValidator.CleanOrEmpty(bios?.GetString("Manufacturer"));
        data.BiosVersion = HardwareValueValidator.CleanOrEmpty(rawBiosVer);
        DateTimeOffset? biosDate = bios?.GetDmtfDate("ReleaseDate");
        data.BiosReleaseDate = biosDate.HasValue ? biosDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : string.Empty;

        // Virtual Machine vs Custom-Built PC vs OEM System detection
        string? vmPlatform = HardwareValueValidator.DetectVirtualizationPlatform(rawMfg, rawModel, rawBiosVer);
        if (!string.IsNullOrEmpty(vmPlatform))
        {
            data.IsVirtualMachine = true;
            data.VirtualizationPlatform = vmPlatform;
            data.HardwareBuildType = $"{loc.Get("common.virtualMachine")} ({vmPlatform})";
        }
        else if (HardwareValueValidator.IsCustomBuiltSystem(rawMfg, rawModel, data.Motherboard, data.SerialNumber))
        {
            data.HardwareBuildType = loc.Get("common.customPc");
        }
        else
        {
            data.HardwareBuildType = loc.Get("common.oemSystem");
        }

        data.FieldReliabilities["manufacturerModel"] = string.IsNullOrWhiteSpace(data.ManufacturerModel)
            ? DataReliability.Unverified : DataReliability.Verified;
        data.FieldReliabilities["serialNumber"] = SerialNumberVerifier.MapToDataReliability(data.SerialVerification.Status);
        data.FieldReliabilities["systemUuid"] = string.IsNullOrWhiteSpace(data.SystemUuid)
            ? DataReliability.Unverified : DataReliability.Verified;
        data.FieldReliabilities["motherboard"] = string.IsNullOrWhiteSpace(data.Motherboard)
            ? DataReliability.Unverified : DataReliability.Verified;
        data.FieldReliabilities["bios"] = string.IsNullOrWhiteSpace(data.BiosSummary)
            ? DataReliability.Unavailable : DataReliability.Verified;

        ct.ThrowIfCancellationRequested();

        // 2. OS
        WmiRow? os = _wmi.Query(@"root\cimv2", "SELECT Caption, OSArchitecture, Version, BuildNumber, InstallDate, LastBootUpTime, TotalVisibleMemorySize, FreePhysicalMemory FROM Win32_OperatingSystem", "OS", "OperatingSystem", warnings).FirstOrDefault();
        data.OsCaption = os?.GetString("Caption") ?? string.Empty;
        data.OsArchitecture = os?.GetString("OSArchitecture") ?? string.Empty;
        data.OsVersion = os?.GetString("Version") ?? string.Empty;
        string rawBuild = os?.GetString("BuildNumber") ?? string.Empty;
        int? ubr = ReadRegistryInt(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR");
        data.OsBuildNumber = !string.IsNullOrWhiteSpace(rawBuild) && ubr is > 0
            ? $"{rawBuild}.{ubr.Value}"
            : rawBuild;
        data.OsDisplayVersion = ReadRegistryString(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion")
            ?? ReadRegistryString(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ReleaseId")
            ?? string.Empty;

        string dvPart = string.IsNullOrWhiteSpace(data.OsDisplayVersion) ? string.Empty : $" | {data.OsDisplayVersion}";
        data.OsSummary = string.IsNullOrWhiteSpace(data.OsCaption)
            ? loc.Get("common.unavailable")
            : $"{data.OsCaption} {data.OsArchitecture}{dvPart} | {data.OsVersion} (Build {data.OsBuildNumber})".Trim();

        DateTimeOffset? installDt = os?.GetDmtfDate("InstallDate");
        data.OsInstallDate = installDt.HasValue ? installDt.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : loc.Get("common.unavailable");

        DateTimeOffset? lastBoot = os?.GetDmtfDate("LastBootUpTime");
        data.LastBootTime = lastBoot;
        if (lastBoot.HasValue)
        {
            data.LastBootText = lastBoot.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            TimeSpan up = DateTimeOffset.Now - lastBoot.Value;
            if (up < TimeSpan.Zero) up = TimeSpan.Zero;
            data.Uptime = up;
            data.UptimeText = loc.LanguageCode == "tr-TR"
                ? $"{(int)up.TotalDays} gün {up.Hours} saat {up.Minutes} dk"
                : $"{(int)up.TotalDays}d {up.Hours}h {up.Minutes}m";
        }
        else
        {
            data.LastBootText = loc.Get("common.unavailable");
            data.UptimeText = loc.Get("common.unavailable");
        }

        // 3. CPU
        IReadOnlyList<WmiRow> cpus = _wmi.Query(@"root\cimv2", "SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, LoadPercentage FROM Win32_Processor", "Hardware", "CPU", warnings);
        WmiRow? cpu = cpus.FirstOrDefault();
        if (cpu is not null)
        {
            data.CpuName = MultiSpaceRegex().Replace(cpu.GetString("Name"), " ");
            data.CpuCores = cpus.Sum(c => c.GetInt("NumberOfCores") ?? 0);
            data.CpuLogicalProcessors = cpus.Sum(c => c.GetInt("NumberOfLogicalProcessors") ?? 0);
            data.CpuMaxClockMhz = cpu.GetInt("MaxClockSpeed") ?? 0;
            data.CpuCurrentLoadPercent = CpuLoadRules.Read(
                cpus.Select(c => c.GetInt("LoadPercentage")),
                () => _wmi.Query(@"root\cimv2", "SELECT LoadPercentage FROM Win32_Processor", "Hardware", "CPU", warnings, recordWarningOnError: false)
                    .Select(c => c.GetInt("LoadPercentage")));
            string socketPrefix = cpus.Count > 1 ? $"{cpus.Count}x " : string.Empty;
            data.CpuSummary = loc.LanguageCode == "tr-TR"
                ? $"{socketPrefix}{data.CpuName} | {data.CpuCores} Çekirdek / {data.CpuLogicalProcessors} İş Parçacığı"
                : $"{socketPrefix}{data.CpuName} | {data.CpuCores} Cores / {data.CpuLogicalProcessors} Threads";
        }

        ct.ThrowIfCancellationRequested();

        // 4. RAM (Installed physical DIMMs vs OS Usable memory + ConfiguredClockSpeed + JEDEC manufacturer normalization)
        ulong? totalVisibleKb = os?.GetULong("TotalVisibleMemorySize");
        ulong? totalMemBytes = cs?.GetULong("TotalPhysicalMemory");
        if (totalVisibleKb is > 0)
        {
            data.TotalRamGb = Math.Round(totalVisibleKb.Value / (1024.0 * 1024.0), 1);
        }
        else if (totalMemBytes is > 0)
        {
            data.TotalRamGb = Math.Round(totalMemBytes.Value / (1024.0 * 1024.0 * 1024.0), 1);
        }

        ulong? freeMemKb = os?.GetULong("FreePhysicalMemory");
        if (freeMemKb is > 0)
        {
            data.FreeRamGb = Math.Round(freeMemKb.Value / (1024.0 * 1024.0), 1);
        }

        IReadOnlyList<WmiRow> ramRows = _wmi.Query(
            @"root\cimv2",
            "SELECT DeviceLocator, Manufacturer, PartNumber, SerialNumber, Capacity, Speed, ConfiguredClockSpeed, SMBIOSMemoryType FROM Win32_PhysicalMemory",
            "Hardware",
            "RAM",
            warnings);

        var ramParts = new List<string>();
        ulong installedBytes = 0;
        foreach (WmiRow r in ramRows)
        {
            ulong cap = r.GetULong("Capacity") ?? 0;
            if (cap == 0) continue;
            installedBytes += cap;

            double capGb = Math.Round(cap / (1024.0 * 1024.0 * 1024.0), 1);
            int ratedSpeed = r.GetInt("Speed") ?? 0;
            int cfgSpeed = r.GetInt("ConfiguredClockSpeed") ?? 0;
            string memType = MapMemoryType(r.GetInt("SMBIOSMemoryType") ?? 0);
            string normMfg = HardwareValueValidator.NormalizeRamManufacturer(r.GetString("Manufacturer"));
            string partNum = HardwareValueValidator.CleanOrEmpty(r.GetString("PartNumber"));
            string serialNum = HardwareValueValidator.CleanOrEmpty(r.GetString("SerialNumber"));

            DataReliability modRel = !string.IsNullOrEmpty(normMfg) || !string.IsNullOrEmpty(partNum)
                ? DataReliability.Verified
                : DataReliability.Supported;

            var mod = new RamModuleInfo
            {
                Slot = r.GetString("DeviceLocator"),
                Manufacturer = string.IsNullOrEmpty(normMfg) ? loc.Get("common.unknown") : normMfg,
                PartNumber = partNum,
                SerialNumber = serialNum,
                CapacityGb = capGb,
                SpeedMhz = ratedSpeed,
                ConfiguredSpeedMhz = cfgSpeed,
                MemoryType = memType,
                Reliability = modRel
            };
            data.RamModules.Add(mod);

            string speedTxt = RamModuleText.Speed(cfgSpeed, ratedSpeed, loc);
            if (speedTxt.Length > 0) speedTxt = " " + speedTxt;

            string typeTxt = string.IsNullOrEmpty(memType) ? string.Empty : $" {memType}";
            string vendorPart = $"{mod.Manufacturer} {mod.PartNumber}".Trim();
            string paren = string.IsNullOrWhiteSpace(vendorPart) ? string.Empty : $" ({vendorPart})";
            ramParts.Add($"{mod.Slot}: {capGb:0.#} GB{typeTxt}{speedTxt}{paren}".Trim());
        }

        if (installedBytes > 0)
        {
            data.InstalledRamGb = Math.Round(installedBytes / (1024.0 * 1024.0 * 1024.0), 1);
            if (data.TotalRamGb <= 0)
            {
                data.TotalRamGb = data.InstalledRamGb;
            }
        }

        if (data.InstalledRamGb > 0 && data.TotalRamGb > 0 && Math.Abs(data.InstalledRamGb - data.TotalRamGb) >= 0.2)
        {
            data.RamTotalSummary = loc.LanguageCode == "tr-TR"
                ? $"{data.InstalledRamGb:0.#} GB ({data.TotalRamGb:0.#} GB kullanılabilir)"
                : $"{data.InstalledRamGb:0.#} GB ({data.TotalRamGb:0.#} GB usable)";
        }
        else if (data.TotalRamGb > 0)
        {
            data.RamTotalSummary = $"{data.TotalRamGb:0.#} GB";
        }
        else
        {
            data.RamTotalSummary = loc.Get("common.unavailable");
        }

        data.RamModulesSummary = ramParts.Count > 0 ? string.Join(" | ", ramParts) : loc.Get("common.unavailable");
        data.FieldReliabilities["ram"] = data.RamModules.Count > 0 ? DataReliability.Verified : DataReliability.Supported;

        // 5. GPU + NVIDIA SMI (isolated per-section fault boundary)
        RunSectionSafely("Hardware", "GPU", warnings, () => CollectGpus(data, loc, warnings));

        // 6. Battery & Chassis
        RunSectionSafely("Hardware", "Battery", warnings, () => CollectBattery(data, loc, warnings));
        data.DeviceType = ResolveChassisType(enc, data.Battery is not null, data.IsVirtualMachine, loc);

        ct.ThrowIfCancellationRequested();

        // 7. Storage (Physical + Physical-backed Logical partitions only)
        RunSectionSafely("Hardware", "Storage", warnings, () => CollectStorage(data, loc, warnings));

        // 8. Monitors core summary + per-display active resolutions
        RunSectionSafely("Hardware", "Monitors", warnings, () => CollectCoreMonitorSummary(data, loc, warnings));

        // 9. Network Adapters (enriched with physical link speed)
        RunSectionSafely("Network", "Adapters", warnings, () => CollectNetwork(data, loc, warnings));

        // 10. Security & Licensing
        RunSectionSafely("Security", "Posture", warnings, () => CollectSecurity(data, cs, loc, warnings));

        // 11. Optional Installed Software Inventory (read-only registry scan when enabled)
        if (options.IncludeInstalledSoftware)
        {
            RunSectionSafely("Software", "InstalledSoftware", warnings, () => CollectInstalledSoftware(data, loc, warnings));
        }

        // Build standardized ordered fields and 4 groups
        BuildStandardFields(data, loc);

        return data;
    }

    private static void RunSectionSafely(string category, string fieldName, IList<CollectionWarning> warnings, Action action)
    {
        try
        {
            action();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            warnings.Add(new CollectionWarning
            {
                Category = category,
                FieldName = fieldName,
                Reason = ex.Message
            });
        }
    }

    private static void CollectInstalledSoftware(CoreInventoryData data, ILocalizer loc, IList<CollectionWarning> warnings)
    {
        var programs = new List<InstalledSoftwareInfo>();
        int unreadable = 0;
        string firstError = string.Empty;

        void Skip(Exception ex)
        {
            if (unreadable++ == 0) firstError = ex.Message;
        }

        void ScanRoot(Func<RegistryKey?> openRoot, string scope, string architecture, string source)
        {
            try
            {
                using RegistryKey? root = openRoot();
                if (root is null) return;

                foreach (string childName in root.GetSubKeyNames())
                {
                    try
                    {
                        using RegistryKey? sub = root.OpenSubKey(childName);
                        if (sub is null) continue;
                        UninstallEntry entry = ReadUninstallEntry(sub);
                        string file = architecture == "32-bit" ? ReadProgramArchitecture(entry.DisplayIcon) : string.Empty;
                        if (SoftwareInventoryRules.ToProgram(entry, scope, architecture, source, file) is { } program)
                        {
                            SoftwareInventoryRules.AddOrMerge(programs, program);
                        }
                    }
                    catch (Exception ex)
                    {
                        Skip(ex);
                    }
                }
            }
            catch (Exception ex)
            {
                Skip(ex);
            }
        }

        const string uninstallPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        const string wow64UninstallPath = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";
        RegistryKey? OfMachine(RegistryView view)
        {
            using RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            return baseKey.OpenSubKey(uninstallPath);
        }

        ScanRoot(() => OfMachine(RegistryView.Registry64), "System", "64-bit", "HKLM (64-bit)");
        ScanRoot(() => OfMachine(RegistryView.Registry32), "System", "32-bit", "HKLM (32-bit)");

        // Programs of the person at the computer, not of an administrator whose password was typed.
        // HKCU\SOFTWARE\...\Uninstall is shared between views; scan primary + explicit WOW6432Node if present
        SessionUser person = SessionUser.Current;
        if (person.CanReadRegistry)
        {
            ScanRoot(() => person.OpenRegistry(uninstallPath, RegistryView.Registry64), "User", string.Empty, "HKCU (User)");
            ScanRoot(() => person.OpenRegistry(wow64UninstallPath, RegistryView.Registry64), "User", "32-bit", "HKCU (32-bit)");
        }
        else
        {
            warnings.Add(new CollectionWarning { Category = "Software", FieldName = "InstalledSoftware", Reason = loc.Get("warning.userDataUnread") });
        }

        if (unreadable > 0)
        {
            // The list would look complete otherwise
            warnings.Add(new CollectionWarning { Category = "Software", FieldName = "InstalledSoftware", Reason = $"{unreadable}x: {firstError}" });
        }

        data.InstalledSoftware = programs
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => s.Version, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => s.Architecture, StringComparer.OrdinalIgnoreCase)
            .ToList();

        data.SoftwareSummary = SoftwareCategorizer.BuildSummary(data.InstalledSoftware);
    }

    /// <summary>What the program file itself says. Only files on a drive of this computer are opened, never a network path.</summary>
    private static string ReadProgramArchitecture(string? displayIcon)
    {
        try
        {
            string? path = ExecutableArchitecture.ProgramFileOf(displayIcon);
            if (path is null || !File.Exists(path) || new DriveInfo(path).DriveType != DriveType.Fixed) return string.Empty;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return ExecutableArchitecture.Read(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        {
            return string.Empty;
        }
    }

    private static UninstallEntry ReadUninstallEntry(RegistryKey key) => new()
    {
        DisplayName = key.GetValue("DisplayName") as string,
        QuietDisplayName = key.GetValue("QuietDisplayName") as string,
        DisplayVersion = key.GetValue("DisplayVersion") as string,
        VersionMajor = key.GetValue("VersionMajor") as int?,
        VersionMinor = key.GetValue("VersionMinor") as int?,
        Publisher = key.GetValue("Publisher") as string,
        InstallDate = key.GetValue("InstallDate") as string,
        InstallLocation = key.GetValue("InstallLocation") as string,
        UninstallString = key.GetValue("UninstallString") as string,
        DisplayIcon = key.GetValue("DisplayIcon") as string,
        ParentKeyName = key.GetValue("ParentKeyName") as string,
        ReleaseType = key.GetValue("ReleaseType") as string,
        IsSystemComponent = key.GetValue("SystemComponent") is 1,
        IsWindowsInstaller = key.GetValue("WindowsInstaller") is 1
    };
}
