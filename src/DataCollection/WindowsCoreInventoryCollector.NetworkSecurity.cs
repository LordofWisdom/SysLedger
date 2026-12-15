using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using ITDeviceReporting.Core.Interfaces;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;
using Microsoft.Win32;

namespace ITDeviceReporting.DataCollection;

public sealed partial class WindowsCoreInventoryCollector
{
    private void CollectNetwork(CoreInventoryData data, ILocalizer loc, IList<CollectionWarning> warnings)
    {
        IReadOnlyList<WmiRow> cfgs = _wmi.Query(
            @"root\cimv2",
            "SELECT Index, Description, MACAddress, IPAddress, DefaultIPGateway, DNSServerSearchOrder, DHCPEnabled FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled = TRUE",
            "Network",
            "NetworkAdapters",
            warnings);

        IReadOnlyList<WmiRow> adapters = _wmi.Query(
            @"root\cimv2",
            "SELECT Index, Speed, NetConnectionStatus FROM Win32_NetworkAdapter WHERE NetConnectionStatus IS NOT NULL",
            "Network",
            "NetworkAdapterSpeed",
            warnings,
            false);

        var speedByIndex = new Dictionary<int, ulong>();
        foreach (WmiRow a in adapters)
        {
            int? idx = a.GetInt("Index");
            ulong? spd = a.GetULong("Speed");
            if (idx.HasValue && spd is > 0 && spd.Value < 1_000_000_000_000UL)
            {
                speedByIndex[idx.Value] = spd.Value;
            }
        }

        var lines = new List<string>();
        foreach (WmiRow c in cfgs)
        {
            string ips = JoinStringArray(c.GetRaw("IPAddress"));
            string gws = JoinStringArray(c.GetRaw("DefaultIPGateway"));
            string dns = JoinStringArray(c.GetRaw("DNSServerSearchOrder"));
            int? idx = c.GetInt("Index");
            string linkSpeed = idx.HasValue && speedByIndex.TryGetValue(idx.Value, out ulong bps)
                ? FormatLinkSpeed(bps)
                : string.Empty;

            var adapter = new NetworkAdapterInfo
            {
                Description = c.GetString("Description"),
                MacAddress = c.GetString("MACAddress"),
                IpAddresses = ips,
                DefaultGateway = gws,
                DnsServers = dns,
                DhcpEnabled = c.GetBool("DHCPEnabled") ?? false,
                IsUp = !string.IsNullOrWhiteSpace(ips),
                LinkSpeed = linkSpeed
            };
            data.NetworkAdapters.Add(adapter);
            string speedSuffix = string.IsNullOrEmpty(linkSpeed) ? string.Empty : $" | {linkSpeed}";
            lines.Add($"{adapter.Description} [IP: {ips} | MAC: {adapter.MacAddress}{speedSuffix}]");
        }

        data.NetworkSummary = lines.Count > 0 ? string.Join(" | ", lines) : loc.Get("common.unavailable");
    }

    private static string FormatLinkSpeed(ulong bps)
    {
        if (bps >= 1_000_000_000UL) return $"{Math.Round(bps / 1_000_000_000.0, 1):0.#} Gbps";
        if (bps >= 1_000_000UL) return $"{Math.Round(bps / 1_000_000.0, 0):0} Mbps";
        if (bps >= 1_000UL) return $"{Math.Round(bps / 1_000.0, 0):0} Kbps";
        return $"{bps} bps";
    }

    private void CollectSecurity(CoreInventoryData data, WmiRow? cs, ILocalizer loc, IList<CollectionWarning> warnings)
    {
        SecuritySummary sec = data.Security;

        // 1. Domain / Entra ID / Workplace Join (Entra ID Registered)
        sec.IsDomainJoined = cs?.GetBool("PartOfDomain") ?? false;
        string domain = cs?.GetString("Domain") ?? string.Empty;
        sec.IsEntraIdJoined = CheckEntraIdJoined();
        (sec.IsWorkplaceJoined, sec.WorkplaceTenantName) = CheckWorkplaceJoined();
        sec.JoinStatusReliability = DataReliability.Verified;

        if (sec.IsDomainJoined && sec.IsEntraIdJoined)
        {
            sec.JoinStatusText = $"Hybrid Joined ({domain} + Entra ID)";
        }
        else if (sec.IsDomainJoined)
        {
            sec.JoinStatusText = $"Domain ({domain})";
        }
        else if (sec.IsEntraIdJoined)
        {
            sec.JoinStatusText = "Microsoft Entra ID";
        }
        else if (sec.IsWorkplaceJoined)
        {
            string wgLabel = string.IsNullOrWhiteSpace(domain) ? loc.Get("common.workgroup") : $"{loc.Get("common.workgroup")} ({domain})";
            string wpLabel = string.IsNullOrWhiteSpace(sec.WorkplaceTenantName)
                ? loc.Get("common.workplaceJoined")
                : $"{loc.Get("common.workplaceJoined")}: {sec.WorkplaceTenantName}";
            sec.JoinStatusText = $"{wgLabel} | {wpLabel}";
        }
        else
        {
            sec.JoinStatusText = string.IsNullOrWhiteSpace(domain)
                ? loc.Get("common.workgroup")
                : $"{loc.Get("common.workgroup")} ({domain})";
        }

        // 2. Secure Boot (Registry — readable without admin)
        int? sbVal = ReadRegistryInt(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled");
        if (sbVal == 1)
        {
            sec.SecureBootEnabled = true;
            sec.SecureBootText = loc.Get("common.enabled");
            sec.SecureBootReliability = DataReliability.Verified;
        }
        else if (sbVal == 0)
        {
            sec.SecureBootEnabled = false;
            sec.SecureBootText = loc.Get("common.disabled");
            sec.SecureBootReliability = DataReliability.Verified;
        }
        else
        {
            sec.SecureBootText = loc.Get("common.unsupported");
            sec.SecureBootReliability = DataReliability.Unavailable;
        }

        // 3. TPM (Win32_Tpm in Admin mode; read-only PnP SecurityDevices fallback in Standard mode)
        WmiRow? tpm = _wmi.Query(@"root\CIMV2\Security\MicrosoftTpm", "SELECT IsActivated_InitialValue, IsEnabled_InitialValue, SpecVersion FROM Win32_Tpm", "Security", "TPM", warnings, false).FirstOrDefault();
        if (tpm is not null)
        {
            bool enabled = tpm.GetBool("IsEnabled_InitialValue") ?? false;
            bool activated = tpm.GetBool("IsActivated_InitialValue") ?? false;
            string spec = tpm.GetString("SpecVersion").Split(',').FirstOrDefault()?.Trim() ?? string.Empty;
            sec.TpmPresent = true;
            sec.TpmReady = enabled && activated;
            sec.TpmSpecVersion = spec;
            sec.TpmReliability = DataReliability.Verified;
            sec.TpmText = sec.TpmReady == true
                ? $"{loc.Get("common.active")} (v{spec})"
                : $"{loc.Get("common.inactive")} (v{spec})";
        }
        else
        {
            // Non-admin read-only fallback: verify TPM hardware presence via PnP SecurityDevices
            WmiRow? tpmPnp = _wmi.Query(
                @"root\cimv2",
                "SELECT Name, Status, DeviceID FROM Win32_PnPEntity WHERE PNPClass = 'SecurityDevices' AND Status = 'OK'",
                "Security",
                "TPM_PnP",
                warnings,
                false).FirstOrDefault(r =>
                    r.GetString("Name").Contains("Trusted Platform Module", StringComparison.OrdinalIgnoreCase) ||
                    r.GetString("DeviceID").Contains("MSFT0101", StringComparison.OrdinalIgnoreCase));

            if (tpmPnp is not null)
            {
                string pnpName = tpmPnp.GetString("Name");
                string ver = pnpName.Contains("2.0", StringComparison.OrdinalIgnoreCase) ? "2.0"
                    : (pnpName.Contains("1.2", StringComparison.OrdinalIgnoreCase) ? "1.2" : string.Empty);
                sec.TpmPresent = true;
                sec.TpmSpecVersion = ver;
                // Do NOT claim TpmReady = true without Win32_Tpm WMI verification
                sec.TpmReady = null;
                sec.TpmReliability = DataReliability.Supported;
                sec.TpmText = loc.Format("common.tpmDetectedPnp", string.IsNullOrEmpty(ver) ? "" : ver).Replace("  ", " ").Trim();
            }
            else
            {
                sec.TpmReliability = DataReliability.Unavailable;
                sec.TpmText = ElevationHelper.IsAdministrator() ? loc.Get("common.unavailable") : loc.Get("common.adminRequired");
            }
        }

        // 4. BitLocker (C:) — Admin WMI primary, Shell Property System.Volume.BitLockerProtection read-only fallback
        WmiRow? bl = _wmi.Query(@"root\CIMV2\Security\MicrosoftVolumeEncryption", "SELECT DriveLetter, ProtectionStatus, ConversionStatus FROM Win32_EncryptableVolume WHERE DriveLetter = 'C:'", "Security", "BitLocker", warnings, false).FirstOrDefault();
        if (bl is not null)
        {
            int prot = bl.GetInt("ProtectionStatus") ?? 0;
            int conv = bl.GetInt("ConversionStatus") ?? 0;
            sec.BitLockerReliability = DataReliability.Verified;
            // Win32_EncryptableVolume:
            // ProtectionStatus: 0=Off (unprotected/suspended), 1=On, 2=Unknown (e.g., locked volume)
            // ConversionStatus: 0=FullyDecrypted, 1=FullyEncrypted, 2=EncryptionInProgress, 3=DecryptionInProgress, 4=EncryptionPaused, 5=DecryptionPaused
            if (prot == 1)
            {
                sec.BitLockerProtected = true;
                sec.BitLockerText = loc.Get("common.bitlockerOn");
            }
            else if (prot == 2)
            {
                sec.BitLockerProtected = null;
                sec.BitLockerText = loc.Get("common.bitlockerLocked");
            }
            else if (conv == 2)
            {
                sec.BitLockerProtected = false;
                sec.BitLockerText = loc.Get("common.bitlockerEncrypting");
            }
            else if (conv == 3)
            {
                sec.BitLockerProtected = false;
                sec.BitLockerText = loc.Get("common.bitlockerDecrypting");
            }
            else if (conv is 1 or 4 or 5)
            {
                sec.BitLockerProtected = false;
                sec.BitLockerText = loc.Get("common.bitlockerSuspended");
            }
            else
            {
                sec.BitLockerProtected = false;
                sec.BitLockerText = loc.Get("common.bitlockerOff");
            }
        }
        else
        {
            int? shellBl = Win32HardwareNative.QueryBitLockerShellProtection(@"C:\");
            if (shellBl.HasValue && shellBl.Value is >= 1 and <= 8 and not 7)
            {
                sec.BitLockerReliability = DataReliability.Supported;
                switch (shellBl.Value)
                {
                    case 1:
                        sec.BitLockerProtected = true;
                        sec.BitLockerText = loc.Get("common.bitlockerOn");
                        break;
                    case 2:
                        sec.BitLockerProtected = false;
                        sec.BitLockerText = loc.Get("common.bitlockerOff");
                        break;
                    case 3:
                        sec.BitLockerProtected = false;
                        sec.BitLockerText = loc.Get("common.bitlockerEncrypting");
                        break;
                    case 4:
                        sec.BitLockerProtected = false;
                        sec.BitLockerText = loc.Get("common.bitlockerDecrypting");
                        break;
                    case 5:
                        sec.BitLockerProtected = false;
                        sec.BitLockerText = loc.Get("common.bitlockerSuspended");
                        break;
                    case 6:
                        sec.BitLockerProtected = true;
                        sec.BitLockerText = loc.Get("common.bitlockerLocked");
                        break;
                    case 8:
                        sec.BitLockerProtected = false;
                        sec.BitLockerText = loc.Get("common.bitlockerWaiting");
                        break;
                }
            }
            else
            {
                sec.BitLockerReliability = DataReliability.Unavailable;
                sec.BitLockerText = ElevationHelper.IsAdministrator() ? loc.Get("common.unavailable") : loc.Get("common.adminRequired");
            }
        }

        // 5. Antivirus (SecurityCenter2) — validate signed executable exists so stale/uninstalled AV registrations are excluded
        CollectAntivirus(sec, loc, warnings);

        // 6. Windows License (exact Windows ApplicationId 55c92734-d682-4d71-983e-d6ec3f16059f so Office licenses never match)
        IReadOnlyList<WmiRow> licRows = _wmi.Query(
            @"root\cimv2",
            "SELECT Name, LicenseStatus, ApplicationId FROM SoftwareLicensingProduct WHERE PartialProductKey IS NOT NULL AND Name LIKE 'Windows%'",
            "OS",
            "WindowsLicense",
            warnings,
            false);
        WmiRow? lic = licRows.FirstOrDefault(r =>
            r.GetString("ApplicationId").Equals("55c92734-d682-4d71-983e-d6ec3f16059f", StringComparison.OrdinalIgnoreCase))
            ?? licRows.FirstOrDefault();

        if (lic is not null)
        {
            int code = lic.GetInt("LicenseStatus") ?? -1;
            sec.LicenseStatusCode = code;
            sec.LicenseName = lic.GetString("Name");
            sec.LicenseReliability = DataReliability.Verified;
            string statusLabel = MapLicenseStatus(code, loc.LanguageCode);
            sec.LicenseText = string.IsNullOrWhiteSpace(sec.LicenseName) ? statusLabel : $"{statusLabel} ({sec.LicenseName})";
        }
        else
        {
            sec.LicenseReliability = DataReliability.Unavailable;
            sec.LicenseText = loc.Get("common.unavailable");
        }
    }

    private void CollectAntivirus(SecuritySummary sec, ILocalizer loc, IList<CollectionWarning> warnings)
    {
        IReadOnlyList<WmiRow> avs = _wmi.Query(
            @"root\SecurityCenter2",
            "SELECT displayName, productState, pathToSignedProductExe, pathToSignedReportingExe FROM AntiVirusProduct",
            "Security",
            "Antivirus",
            warnings,
            false);

        WmiRow? defenderRow = _wmi.Query(
            @"root\Microsoft\Windows\Defender",
            "SELECT RealTimeProtectionEnabled, AntivirusEnabled FROM MSFT_MpComputerStatus",
            "Security",
            "WindowsDefender",
            warnings,
            false).FirstOrDefault();
        bool? defenderRt = defenderRow?.GetBool("RealTimeProtectionEnabled");

        if (avs.Count > 0)
        {
            var avLabels = new List<string>();
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool anyActive = false;

            foreach (WmiRow av in avs)
            {
                string name = av.GetString("displayName");
                if (string.IsNullOrWhiteSpace(name)) continue;

                string prodExe = av.GetString("pathToSignedProductExe");
                string repExe = av.GetString("pathToSignedReportingExe");
                bool isBuiltInDefender = name.Contains("Windows Defender", StringComparison.OrdinalIgnoreCase) ||
                                         name.Contains("Microsoft Defender", StringComparison.OrdinalIgnoreCase) ||
                                         prodExe.StartsWith("windowsdefender://", StringComparison.OrdinalIgnoreCase);

                // Exclude ghost/stale WMI registrations whose signed product binary no longer exists on disk
                if (!isBuiltInDefender && !SignedProductBinaryExists(prodExe, repExe))
                {
                    continue;
                }

                int state = av.GetInt("productState") ?? 0;
                // SecurityCenter2 productState: nibble at bits 12..15 -> 0x1 = Enabled/Running; 0x0 = Disabled; 0x2 = Snoozed/Expired
                int rtNibble = (state >> 12) & 0xF;
                bool active = rtNibble == 1;

                // Cross-verify Windows Defender with authoritative MSFT_MpComputerStatus when available
                if (isBuiltInDefender && defenderRt.HasValue)
                {
                    active = defenderRt.Value;
                }

                string dedupKey = $"{name}|{active}";
                if (!seenNames.Add(dedupKey)) continue;

                if (active) anyActive = true;
                avLabels.Add($"{name} ({(active ? loc.Get("common.active") : loc.Get("common.inactive"))})");
            }

            if (avLabels.Count > 0)
            {
                sec.AntivirusActive = anyActive;
                sec.AntivirusText = string.Join(" | ", avLabels);
                sec.AntivirusReliability = DataReliability.Verified;
                return;
            }
        }

        // Fallback to Windows Defender WMI if SecurityCenter2 returned no valid installed products
        if (defenderRt.HasValue)
        {
            sec.AntivirusActive = defenderRt.Value;
            sec.AntivirusText = $"Windows Defender ({(defenderRt.Value ? loc.Get("common.active") : loc.Get("common.inactive"))})";
            sec.AntivirusReliability = DataReliability.Verified;
        }
        else
        {
            sec.AntivirusReliability = DataReliability.Unavailable;
            sec.AntivirusText = loc.Get("common.unavailable");
        }
    }

    private static bool SignedProductBinaryExists(string prodExe, string repExe)
    {
        foreach (string rawPath in new[] { prodExe, repExe })
        {
            if (string.IsNullOrWhiteSpace(rawPath)) continue;
            if (rawPath.StartsWith("windowsdefender://", StringComparison.OrdinalIgnoreCase)) return true;

            string expanded = Environment.ExpandEnvironmentVariables(rawPath.Trim().Trim('"'));
            try
            {
                if (File.Exists(expanded)) return true;
            }
            catch
            {
                // Ignore malformed paths
            }
        }

        return false;
    }

    private static bool CheckEntraIdJoined()
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\CloudDomainJoin\JoinInfo");
            return key is not null && key.GetSubKeyNames().Length > 0;
        }
        catch
        {
            return false;
        }
    }

    private static (bool Joined, string TenantName) CheckWorkplaceJoined()
    {
        try
        {
            using RegistryKey? joinInfo = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\WorkplaceJoin\JoinInfo");
            if (joinInfo is null || joinInfo.GetSubKeyNames().Length == 0)
            {
                return (false, string.Empty);
            }

            string tenantName = string.Empty;
            using RegistryKey? tenantInfo = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\WorkplaceJoin\TenantInfo");
            if (tenantInfo is not null)
            {
                foreach (string sub in tenantInfo.GetSubKeyNames())
                {
                    using RegistryKey? tk = tenantInfo.OpenSubKey(sub);
                    string? name = tk?.GetValue("TenantName")?.ToString()?.Trim()
                        ?? tk?.GetValue("DisplayName")?.ToString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        tenantName = name;
                        break;
                    }
                }
            }

            // Fallback: read WorkplaceTenantName from dsregcmd /status if registry didn't store friendly tenant name
            if (string.IsNullOrEmpty(tenantName))
            {
                tenantName = TryReadWorkplaceTenantFromDsregCmd();
            }

            return (true, tenantName);
        }
        catch
        {
            return (false, string.Empty);
        }
    }

    private static string TryReadWorkplaceTenantFromDsregCmd()
    {
        try
        {
            string exe = Path.Combine(Environment.SystemDirectory, "dsregcmd.exe");
            ProcessRunResult run = SafeProcessRunner.TryRunProtectedExecutable(exe, ["/status"], timeoutMs: 3000);
            if (!run.Succeeded || string.IsNullOrWhiteSpace(run.StdOut)) return string.Empty;

            foreach (string line in run.StdOut.Split('\n'))
            {
                if (line.Contains("WorkplaceTenantName", StringComparison.OrdinalIgnoreCase))
                {
                    int idx = line.IndexOf(':');
                    if (idx >= 0 && idx + 1 < line.Length)
                    {
                        return line[(idx + 1)..].Trim();
                    }
                }
            }
        }
        catch
        {
            // Optional enrichment
        }

        return string.Empty;
    }

    private static void BuildStandardFields(CoreInventoryData data, ILocalizer loc)
    {
        string Val(string? s) => string.IsNullOrWhiteSpace(s) ? loc.Get("common.unverified") : s;

        data.StandardFields =
        [
            new(loc.Get("field.deviceType"), Val(data.DeviceType)),
            new(loc.Get("field.computerName"), Val(data.ComputerName)),
            new(loc.Get("field.activeUser"), Val(data.ActiveUser)),
            new(loc.Get("field.manufacturerModel"), Val(data.ManufacturerModel)),
            new(loc.Get("field.serialNumber"), Val(data.SerialNumber)),
            new(loc.Get("field.motherboard"), Val(data.Motherboard)),
            new(loc.Get("field.bios"), Val(data.BiosSummary)),
            new(loc.Get("field.cpu"), Val(data.CpuSummary)),
            new(loc.Get("field.ramTotal"), Val(data.RamTotalSummary)),
            new(loc.Get("field.ramModules"), Val(data.RamModulesSummary)),
            new(loc.Get("field.gpu"), Val(data.GpuSummary)),
            new(loc.Get("field.monitors"), Val(data.MonitorsSummary)),
            new(loc.Get("field.resolution"), Val(data.ResolutionSummary)),
            new(loc.Get("field.storage"), Val(data.StorageSummary)),
            new(loc.Get("field.systemDrive"), Val(data.SystemDriveSummary)),
            new(loc.Get("field.battery"), Val(data.BatterySummary)),
            new(loc.Get("field.os"), Val(data.OsSummary)),
            new(loc.Get("field.license"), Val(data.Security.LicenseText)),
            new(loc.Get("field.osInstallDate"), Val(data.OsInstallDate)),
            new(loc.Get("field.lastBoot"), Val(data.LastBootText)),
            new(loc.Get("field.uptime"), Val(data.UptimeText)),
            new(loc.Get("field.networkAdapters"), Val(data.NetworkSummary)),
            new(loc.Get("field.joinStatus"), Val(data.Security.JoinStatusText)),
            new(loc.Get("field.secureBoot"), Val(data.Security.SecureBootText)),
            new(loc.Get("field.tpm"), Val(data.Security.TpmText)),
            new(loc.Get("field.bitlocker"), Val(data.Security.BitLockerText)),
            new(loc.Get("field.antivirus"), Val(data.Security.AntivirusText))
        ];

        data.FieldGroups =
        [
            new(loc.Get("group.device"), [
                loc.Get("field.deviceType"), loc.Get("field.computerName"), loc.Get("field.activeUser"),
                loc.Get("field.manufacturerModel"), loc.Get("field.serialNumber"), loc.Get("field.motherboard"), loc.Get("field.bios")
            ]),
            new(loc.Get("group.hardware"), [
                loc.Get("field.cpu"), loc.Get("field.ramTotal"), loc.Get("field.ramModules"), loc.Get("field.gpu"),
                loc.Get("field.monitors"), loc.Get("field.resolution"), loc.Get("field.storage"), loc.Get("field.systemDrive"), loc.Get("field.battery")
            ]),
            new(loc.Get("group.osSecurity"), [
                loc.Get("field.os"), loc.Get("field.license"), loc.Get("field.osInstallDate"), loc.Get("field.lastBoot"),
                loc.Get("field.uptime"), loc.Get("field.joinStatus"), loc.Get("field.secureBoot"), loc.Get("field.tpm"),
                loc.Get("field.bitlocker"), loc.Get("field.antivirus")
            ]),
            new(loc.Get("group.network"), [loc.Get("field.networkAdapters")])
        ];
    }

    private static string ResolveChassisType(WmiRow? enclosure, bool hasBattery, bool isVm, ILocalizer loc)
    {
        if (isVm) return loc.Get("common.virtualMachine");

        if (enclosure?.GetRaw("ChassisTypes") is ushort[] codes && codes.Length > 0)
        {
            ushort code = codes[0];
            if (code is 8 or 9 or 10 or 11 or 12 or 14 or 31 or 32) return loc.Get("chassis.laptop");
            if (code is 13) return loc.Get("chassis.allInOne");
            if (code is 30) return loc.Get("chassis.tablet");
            if (code is 3 or 4 or 5 or 6 or 7 or 15 or 16) return loc.Get("chassis.desktop");
            if (code is 17 or 23) return loc.Get("chassis.server");
        }

        return hasBattery ? loc.Get("chassis.laptop") : loc.Get("chassis.desktop");
    }

    private static string MapMemoryType(int code) => code switch
    {
        20 => "DDR",
        21 => "DDR2",
        24 => "DDR3",
        26 => "DDR4",
        30 => "LPDDR4",
        34 => "DDR5",
        35 => "LPDDR5",
        _ => string.Empty
    };

    private static string MapMediaType(int code) => code switch
    {
        3 => "HDD",
        4 => "SSD",
        5 => "SCM",
        _ => "Disk"
    };

    private static string MapBusType(int code) => code switch
    {
        3 => "ATA",
        7 => "USB",
        8 => "RAID",
        11 => "SATA",
        17 => "NVMe",
        _ => "Other"
    };

    private static string MapDiskHealth(int code) => code switch
    {
        0 => "Healthy",
        1 => "Warning",
        2 => "Unhealthy",
        _ => "Unknown"
    };

    private static string MapLicenseStatus(int code, string lang)
    {
        if (lang == "tr-TR")
        {
            return code switch
            {
                0 => "Lisanssız",
                1 => "Etkinleştirildi",
                2 => "Deneme Süresi",
                3 => "Ek Süre",
                4 => "Süresi Doldu",
                5 => "Etkin Değil",
                6 => "Uzatılmış Ek Süre",
                _ => $"Durum {code}"
            };
        }

        return code switch
        {
            0 => "Unlicensed",
            1 => "Licensed",
            2 => "OOB Grace",
            3 => "OOT Grace",
            4 => "Non-Genuine Grace",
            5 => "Notification",
            6 => "Extended Grace",
            _ => $"Status {code}"
        };
    }

    private static string JoinStringArray(object? raw)
    {
        if (raw is string[] arr)
        {
            return string.Join(", ", arr.Where(s => !string.IsNullOrWhiteSpace(s)));
        }

        return raw?.ToString()?.Trim() ?? string.Empty;
    }

    private static string? ReadRegistryString(RegistryHive hive, string subKey, string valueName)
    {
        try
        {
            using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using RegistryKey? key = baseKey.OpenSubKey(subKey);
            return key?.GetValue(valueName)?.ToString()?.Trim();
        }
        catch
        {
            return null;
        }
    }

    private static int? ReadRegistryInt(RegistryHive hive, string subKey, string valueName)
    {
        try
        {
            using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using RegistryKey? key = baseKey.OpenSubKey(subKey);
            object? val = key?.GetValue(valueName);
            return val is null ? null : Convert.ToInt32(val);
        }
        catch
        {
            return null;
        }
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiSpaceRegex();

    [GeneratedRegex(@"VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4}", RegexOptions.IgnoreCase)]
    private static partial Regex PciVenDevRegex();
}
