using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Net.Sockets;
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
    private void CollectNetwork(CoreInventoryData data, ILocalizer loc, IList<CollectionWarning> warnings)
    {
        IReadOnlyList<WmiRow> cfgs = _wmi.Query(
            @"root\cimv2",
            "SELECT Index, Description, MACAddress, IPAddress, IPSubnet, DefaultIPGateway, DNSServerSearchOrder, DHCPEnabled, SettingID FROM Win32_NetworkAdapterConfiguration",
            "Network",
            "NetworkAdapters",
            warnings);

        IReadOnlyList<WmiRow> wmiAdapters = _wmi.Query(
            @"root\cimv2",
            "SELECT Index, Name, Description, NetConnectionID, Speed, NetConnectionStatus, PhysicalAdapter, PNPDeviceID, GUID, MACAddress FROM Win32_NetworkAdapter",
            "Network",
            "NetworkAdapterDetails",
            warnings,
            false);

        Dictionary<string, string> vlanByGuid = ReadAdapterVlansFromRegistry();

        var cfgByGuid = new Dictionary<string, WmiRow>(StringComparer.OrdinalIgnoreCase);
        var cfgByIndex = new Dictionary<int, WmiRow>();
        foreach (WmiRow cfg in cfgs)
        {
            string settingId = cfg.GetString("SettingID");
            if (!string.IsNullOrWhiteSpace(settingId)) cfgByGuid[settingId] = cfg;
            int? idx = cfg.GetInt("Index");
            if (idx.HasValue) cfgByIndex[idx.Value] = cfg;
        }

        var wmiByGuid = new Dictionary<string, WmiRow>(StringComparer.OrdinalIgnoreCase);
        var wmiByDesc = new Dictionary<string, WmiRow>(StringComparer.OrdinalIgnoreCase);
        foreach (WmiRow a in wmiAdapters)
        {
            string guid = a.GetString("GUID");
            if (!string.IsNullOrWhiteSpace(guid)) wmiByGuid[guid] = a;
            string desc = a.GetString("Description");
            if (!string.IsNullOrWhiteSpace(desc) && !wmiByDesc.ContainsKey(desc)) wmiByDesc[desc] = a;
        }

        NetworkInterface[] netIfs = [];
        try
        {
            netIfs = NetworkInterface.GetAllNetworkInterfaces();
        }
        catch (Exception ex)
        {
            warnings.Add(new CollectionWarning
            {
                Category = "Network",
                FieldName = "NetworkInterface",
                Reason = ex.Message
            });
        }

        var collected = new List<NetworkAdapterInfo>();
        var seenGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (NetworkInterface ni in netIfs)
        {
            if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            string desc = (ni.Description ?? string.Empty).Trim();
            string name = (ni.Name ?? string.Empty).Trim();
            if (IsNoiseKernelAdapter(name, desc)) continue;

            string guid = (ni.Id ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(guid)) seenGuids.Add(guid);

            wmiByGuid.TryGetValue(guid, out WmiRow? wmiRow);
            if (wmiRow is null && !string.IsNullOrWhiteSpace(desc)) wmiByDesc.TryGetValue(desc, out wmiRow);

            WmiRow? cfgRow = null;
            if (!string.IsNullOrWhiteSpace(guid)) cfgByGuid.TryGetValue(guid, out cfgRow);
            if (cfgRow is null && wmiRow?.GetInt("Index") is int wmiIdx) cfgByIndex.TryGetValue(wmiIdx, out cfgRow);

            string pnpId = wmiRow?.GetString("PNPDeviceID") ?? string.Empty;
            (string category, string mediaKind, bool isVirtual, bool isVpn) =
                NetworkAdapterClassifier.Classify(name, desc, ni.NetworkInterfaceType, pnpId);

            // Override Physical hint from WMI when WMI explicitly flags non-physical and classifier didn't catch it
            if (!isVirtual && !isVpn && wmiRow?.GetBool("PhysicalAdapter") == false)
            {
                isVirtual = true;
                category = "Virtual";
                if (mediaKind == "Other") mediaKind = "Virtual";
            }

            bool isUp = ni.OperationalStatus == OperationalStatus.Up;
            string connStatus = NetworkAdapterClassifier.MapOperationalStatus(ni.OperationalStatus);

            // Include all UP adapters (Physical/Virtual/VPN) and disconnected Physical/VPN adapters; skip disconnected virtual clutter
            if (!isUp && isVirtual && !isVpn) continue;

            var ipv4List = new List<string>();
            var ipv6List = new List<string>();
            var subnetList = new List<string>();
            var gwList = new List<string>();
            var dnsList = new List<string>();
            bool dhcpEnabled = cfgRow?.GetBool("DHCPEnabled") ?? false;

            try
            {
                IPInterfaceProperties ipProps = ni.GetIPProperties();
                try
                {
                    IPv4InterfaceProperties? v4Props = ipProps.GetIPv4Properties();
                    if (v4Props is not null) dhcpEnabled = v4Props.IsDhcpEnabled;
                }
                catch { /* IPv4 not bound on this adapter */ }

                foreach (UnicastIPAddressInformation uni in ipProps.UnicastAddresses)
                {
                    if (uni.Address.AddressFamily == AddressFamily.InterNetwork)
                    {
                        string ipStr = uni.Address.ToString();
                        if (!ipv4List.Contains(ipStr, StringComparer.OrdinalIgnoreCase)) ipv4List.Add(ipStr);
                        string mask = uni.IPv4Mask?.ToString() ?? string.Empty;
                        if (!string.IsNullOrWhiteSpace(mask) && mask != "0.0.0.0")
                        {
                            string maskFmt = uni.PrefixLength > 0 ? $"{mask} (/{uni.PrefixLength})" : mask;
                            if (!subnetList.Contains(maskFmt, StringComparer.OrdinalIgnoreCase)) subnetList.Add(maskFmt);
                        }
                    }
                    else if (uni.Address.AddressFamily == AddressFamily.InterNetworkV6)
                    {
                        string ip6 = uni.Address.ToString();
                        if (!ipv6List.Contains(ip6, StringComparer.OrdinalIgnoreCase)) ipv6List.Add(ip6);
                    }
                }

                foreach (GatewayIPAddressInformation gw in ipProps.GatewayAddresses)
                {
                    string g = gw.Address.ToString();
                    if (!string.IsNullOrWhiteSpace(g) && g != "0.0.0.0" && g != "::" && !gwList.Contains(g, StringComparer.OrdinalIgnoreCase))
                        gwList.Add(g);
                }

                foreach (System.Net.IPAddress dns in ipProps.DnsAddresses)
                {
                    string d = dns.ToString();
                    if (!string.IsNullOrWhiteSpace(d) && !d.StartsWith("fec0:", StringComparison.OrdinalIgnoreCase) && !dnsList.Contains(d, StringComparer.OrdinalIgnoreCase))
                        dnsList.Add(d);
                }
            }
            catch
            {
                // Fallback to WMI IP config if managed IPInterfaceProperties fails
                if (cfgRow is not null)
                {
                    (string v4, string v6) = NetworkAdapterClassifier.SplitIpVersions(ToStringArray(cfgRow.GetRaw("IPAddress")));
                    if (!string.IsNullOrWhiteSpace(v4)) ipv4List.Add(v4);
                    if (!string.IsNullOrWhiteSpace(v6)) ipv6List.Add(v6);
                    string wmiSub = JoinStringArray(cfgRow.GetRaw("IPSubnet"));
                    if (!string.IsNullOrWhiteSpace(wmiSub)) subnetList.Add(wmiSub);
                    string wmiGw = JoinStringArray(cfgRow.GetRaw("DefaultIPGateway"));
                    if (!string.IsNullOrWhiteSpace(wmiGw)) gwList.Add(wmiGw);
                    string wmiDns = JoinStringArray(cfgRow.GetRaw("DNSServerSearchOrder"));
                    if (!string.IsNullOrWhiteSpace(wmiDns)) dnsList.Add(wmiDns);
                }
            }

            string rawMac = string.Empty;
            try
            {
                byte[] macBytes = ni.GetPhysicalAddress().GetAddressBytes();
                if (macBytes.Length == 6 && macBytes.Any(b => b != 0))
                {
                    rawMac = string.Join(":", macBytes.Select(b => b.ToString("X2", CultureInfo.InvariantCulture)));
                }
            }
            catch { /* ignore */ }
            if (string.IsNullOrWhiteSpace(rawMac))
            {
                rawMac = NetworkAdapterClassifier.FormatMacAddress(cfgRow?.GetString("MACAddress") ?? wmiRow?.GetString("MACAddress"));
            }

            long speedVal = ni.Speed;
            ulong effectiveBps = speedVal > 0 && speedVal < 1_000_000_000_000L
                ? (ulong)speedVal
                : (wmiRow?.GetULong("Speed") is ulong ws && ws > 0 && ws < 1_000_000_000_000UL ? ws : 0UL);
            string linkSpeed = (isUp && effectiveBps > 0) ? FormatLinkSpeed(effectiveBps) : string.Empty;

            vlanByGuid.TryGetValue(guid, out string? vlanId);

            string v4Joined = string.Join(", ", ipv4List);
            string v6Joined = string.Join(", ", ipv6List);
            string allIps = string.Join(", ", new[] { v4Joined, v6Joined }.Where(s => !string.IsNullOrWhiteSpace(s)));

            collected.Add(new NetworkAdapterInfo
            {
                Name = name,
                Description = string.IsNullOrWhiteSpace(desc) ? name : desc,
                AdapterCategory = category,
                MediaKind = mediaKind,
                ConnectionStatus = connStatus,
                MacAddress = rawMac,
                IpAddresses = allIps,
                Ipv4Addresses = v4Joined,
                Ipv6Addresses = v6Joined,
                SubnetMasks = string.Join(", ", subnetList),
                DefaultGateway = string.Join(", ", gwList),
                DnsServers = string.Join(", ", dnsList),
                VlanId = vlanId ?? string.Empty,
                DhcpEnabled = dhcpEnabled,
                IsUp = isUp,
                IsVirtual = isVirtual,
                IsVpn = isVpn,
                LinkSpeed = linkSpeed
            });
        }

        // Fallback if NetworkInterface API returned nothing (use WMI IPEnabled configs)
        if (collected.Count == 0)
        {
            foreach (WmiRow c in cfgs)
            {
                string ips = JoinStringArray(c.GetRaw("IPAddress"));
                if (string.IsNullOrWhiteSpace(ips)) continue;
                (string v4, string v6) = NetworkAdapterClassifier.SplitIpVersions(ToStringArray(c.GetRaw("IPAddress")));
                string desc = c.GetString("Description");
                (string cat, string media, bool isVirt, bool isVpn) = NetworkAdapterClassifier.Classify(desc, desc, NetworkInterfaceType.Unknown);
                collected.Add(new NetworkAdapterInfo
                {
                    Name = desc,
                    Description = desc,
                    AdapterCategory = cat,
                    MediaKind = media,
                    ConnectionStatus = "Connected",
                    MacAddress = NetworkAdapterClassifier.FormatMacAddress(c.GetString("MACAddress")),
                    IpAddresses = ips,
                    Ipv4Addresses = v4,
                    Ipv6Addresses = v6,
                    SubnetMasks = JoinStringArray(c.GetRaw("IPSubnet")),
                    DefaultGateway = JoinStringArray(c.GetRaw("DefaultIPGateway")),
                    DnsServers = JoinStringArray(c.GetRaw("DNSServerSearchOrder")),
                    DhcpEnabled = c.GetBool("DHCPEnabled") ?? false,
                    IsUp = true,
                    IsVirtual = isVirt,
                    IsVpn = isVpn
                });
            }
        }

        // Sort: Connected Physical -> Connected VPN -> Connected Virtual -> Disconnected Physical/VPN
        data.NetworkAdapters = collected
            .OrderByDescending(a => a.IsUp)
            .ThenBy(a => a.IsVirtual ? (a.IsVpn ? 1 : 2) : 0)
            .ThenBy(a => string.IsNullOrWhiteSpace(a.DefaultGateway) ? 1 : 0)
            .ThenBy(a => a.Description, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var activeLines = new List<string>();
        foreach (NetworkAdapterInfo adapter in data.NetworkAdapters.Where(a => a.IsUp))
        {
            string speedSuffix = string.IsNullOrEmpty(adapter.LinkSpeed) ? string.Empty : $" | {adapter.LinkSpeed}";
            string ipDisplay = !string.IsNullOrWhiteSpace(adapter.Ipv4Addresses) ? adapter.Ipv4Addresses : adapter.IpAddresses;
            string tag = adapter.IsVpn ? "VPN" : (adapter.IsVirtual ? "Virtual" : adapter.MediaKind);
            activeLines.Add($"{adapter.Description} ({tag}) [IP: {ipDisplay} | MAC: {adapter.MacAddress}{speedSuffix}]");
        }

        data.NetworkSummary = activeLines.Count > 0
            ? string.Join(" | ", activeLines)
            : (data.NetworkAdapters.Count > 0 ? loc.Get("common.disconnected") : loc.Get("common.unavailable"));
    }

    private static bool IsNoiseKernelAdapter(string name, string desc) =>
        NetworkAdapterClassifier.IsFilterOrNoiseInterface(name, desc);

    private static Dictionary<string, string> ReadAdapterVlansFromRegistry()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using RegistryKey? classKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}");
            if (classKey is null) return map;

            foreach (string sub in classKey.GetSubKeyNames())
            {
                if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;
                try
                {
                    using RegistryKey? sk = classKey.OpenSubKey(sub);
                    if (sk is null) continue;
                    string? guid = sk.GetValue("NetCfgInstanceId")?.ToString()?.Trim();
                    if (string.IsNullOrWhiteSpace(guid)) continue;

                    string? rawVlan = sk.GetValue("VlanID")?.ToString()?.Trim()
                        ?? sk.GetValue("VLANID")?.ToString()?.Trim()
                        ?? sk.GetValue("*VlanID")?.ToString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(rawVlan) &&
                        int.TryParse(rawVlan, NumberStyles.Integer, CultureInfo.InvariantCulture, out int vid) &&
                        vid > 0 && vid <= 4094)
                    {
                        map[guid] = vid.ToString(CultureInfo.InvariantCulture);
                    }
                }
                catch { /* skip inaccessible subkey */ }
            }
        }
        catch { /* registry unavailable */ }
        return map;
    }

    private static string[] ToStringArray(object? raw)
    {
        if (raw is string[] arr) return arr;
        string s = raw?.ToString()?.Trim() ?? string.Empty;
        return string.IsNullOrWhiteSpace(s) ? [] : [s];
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
        sec.FirmwareType = Win32HardwareNative.GetBootFirmwareType();
        int? sbVal = ReadRegistryInt(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled");
        if (sec.FirmwareType == "Legacy BIOS")
        {
            // Legacy (CSM/MBR) boot: Secure Boot cannot be turned on without converting to UEFI first.
            sec.SecureBootEnabled = false;
            sec.SecureBootText = loc.Get("secureBoot.legacyBios");
            sec.SecureBootReliability = DataReliability.Verified;
        }
        else if (sbVal == 1)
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
            // Filtering on the Windows ApplicationId lets the licensing provider skip non-Windows products;
            // the previous Name LIKE filter enumerated every product (~1.7 s per report on a Windows 10 22H2 device).
            "SELECT Name, LicenseStatus, ApplicationId FROM SoftwareLicensingProduct WHERE ApplicationId = '55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL",
            "OS",
            "WindowsLicense",
            warnings,
            false);
        if (licRows.Count == 0)
        {
            // Fallback for providers that reject the ApplicationId filter: previous broader query.
            licRows = _wmi.Query(
                @"root\cimv2",
                "SELECT Name, LicenseStatus, ApplicationId FROM SoftwareLicensingProduct WHERE PartialProductKey IS NOT NULL AND Name LIKE 'Windows%'",
                "OS",
                "WindowsLicenseFallback",
                warnings,
                false);
        }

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
