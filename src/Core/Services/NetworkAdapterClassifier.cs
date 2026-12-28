using System.Net.NetworkInformation;

namespace ITDeviceReporting.Core.Services;

/// <summary>
/// Pure, testable classifier for Windows network adapters: Physical vs Virtual vs VPN,
/// media type (Ethernet, Wi-Fi, Mobile Broadband, VPN, Virtual, Bluetooth), and IPv4/IPv6 formatting.
/// </summary>
public static class NetworkAdapterClassifier
{
    public static (string Category, string MediaKind, bool IsVirtual, bool IsVpn) Classify(
        string? name,
        string? description,
        NetworkInterfaceType interfaceType,
        string? pnpDeviceId = null,
        bool? reportedPhysical = null)
    {
        (string category, string media, bool isVirtual, bool isVpn) = ClassifyByText(name, description, interfaceType, pnpDeviceId);
        // Windows says "not physical" for an adapter that no name rule recognized
        return reportedPhysical == false && !isVirtual && !isVpn
            ? ("Virtual", media == "Other" ? "Virtual" : media, true, false)
            : (category, media, isVirtual, isVpn);
    }

    /// <summary>Virtual adapters that are not connected only add clutter; everything else belongs in the report.</summary>
    public static bool IsListed(bool isUp, bool isVirtual, bool isVpn) => isUp || !isVirtual || isVpn;

    private static (string Category, string MediaKind, bool IsVirtual, bool IsVpn) ClassifyByText(
        string? name,
        string? description,
        NetworkInterfaceType interfaceType,
        string? pnpDeviceId)
    {
        // A person can call the connection of a real card "Office VPN", so the name of a PCI or USB device does not count.
        bool isDevice = pnpDeviceId is not null &&
                        (pnpDeviceId.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase) ||
                         pnpDeviceId.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase));
        string combined = isDevice && !string.IsNullOrWhiteSpace(description) ? description.Trim() : $"{name} {description}".Trim();

        // The DirectAccess tunnel exists on every computer, also where nobody set it up. It is listed only while connected.
        if (ContainsAny(combined, "IP-HTTPS"))
        {
            return ("Virtual", "Virtual", IsVirtual: true, IsVpn: false);
        }

        // 1. VPN / Tunnel adapters first (many VPNs present as Ethernet or Tunnel)
        bool isVpn = interfaceType == NetworkInterfaceType.Tunnel ||
                     interfaceType == NetworkInterfaceType.Ppp ||
                     ContainsAny(combined,
                         "VPN", "WireGuard", "OpenVPN", "TAP-Windows", "Wintun", "Cisco AnyConnect",
                         "Cisco Secure Client", "GlobalProtect", "PANGP", "Fortinet", "FortiSSL",
                         "Pulse Secure", "Juniper", "Tailscale", "ZeroTier", "NordLynx", "ProtonVPN",
                         "CloudflareWARP", "WARP", "Check Point Virtual", "SonicWall", "IKEv2",
                         "L2TP", "PPTP", "SSTP", "WAN Miniport");

        if (isVpn)
        {
            return ("VPN", "VPN", IsVirtual: true, IsVpn: true);
        }

        // 2. Virtual switches / Hypervisors / Containers / Loopback
        bool isVirtual = interfaceType == NetworkInterfaceType.Loopback ||
                         ContainsAny(combined,
                             "Hyper-V", "vEthernet", "WSL", "VMware", "VirtualBox", "Virtual Ethernet",
                             "Virtual Adapter", "Virtual Switch", "Microsoft Wi-Fi Direct",
                             "Microsoft Kernel Debug", "Npcap Loopback", "KM-TEST", "Docker",
                             "ZeroTier", "Parallels", "QEMU", "Red Hat VirtIO", "VirtIO",
                             "Teredo", "6to4", "ISATAP", "Bluetooth Device (Personal Area Network)") ||
                         (!string.IsNullOrWhiteSpace(pnpDeviceId) &&
                          (pnpDeviceId.StartsWith("ROOT\\", StringComparison.OrdinalIgnoreCase) ||
                           pnpDeviceId.StartsWith("SWD\\", StringComparison.OrdinalIgnoreCase)));

        // Before Wi-Fi: mobile broadband cards are often called "Wireless"
        if (!isVirtual && interfaceType is (NetworkInterfaceType.Wwanpp or NetworkInterfaceType.Wwanpp2))
        {
            return ("Physical", "Mobile Broadband", IsVirtual: false, IsVpn: false);
        }

        if (interfaceType == NetworkInterfaceType.Wireless80211 ||
            ContainsAny(combined, "Wi-Fi", "WiFi", "Wireless", "802.11", "WLAN"))
        {
            return isVirtual
                ? ("Virtual", "Wi-Fi (Virtual)", IsVirtual: true, IsVpn: false)
                : ("Physical", "Wi-Fi", IsVirtual: false, IsVpn: false);
        }

        if (ContainsAny(combined, "Bluetooth"))
        {
            return ("Physical", "Bluetooth", IsVirtual: false, IsVpn: false);
        }

        if (isVirtual)
        {
            return ("Virtual", "Virtual", IsVirtual: true, IsVpn: false);
        }

        if (interfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.FastEthernetT or NetworkInterfaceType.FastEthernetFx)
        {
            return ("Physical", "Ethernet", IsVirtual: false, IsVpn: false);
        }

        if (ContainsAny(combined, "Ethernet", "GbE", "LAN", "NIC", "Realtek PCIe", "Intel(R) Ethernet", "Broadcom", "Marvell", "Aquantia", "USB GbE"))
        {
            return ("Physical", "Ethernet", IsVirtual: false, IsVpn: false);
        }

        return ("Physical", "Other", IsVirtual: false, IsVpn: false);
    }

    /// <summary>
    /// True for binding-layer pseudo interfaces that are not network adapters on their own:
    /// NDIS LightWeight Filter instances (WFP, QoS, VPN client filters such as "Ethernet-WFP 802.3 MAC Layer
    /// LightWeight Filter-0000"), filter drivers, packet schedulers, kernel debug and legacy tunnel stubs.
    /// Windows 10 exposes these through <c>NetworkInterface.GetAllNetworkInterfaces()</c> next to the real adapter
    /// (same MAC), which otherwise inflates Physical/VPN counts and can report a "connected VPN" that does not exist.
    /// </summary>
    public static bool IsFilterOrNoiseInterface(string? name, string? description)
    {
        string combined = $"{name} {description}";
        return ContainsAny(combined,
                   "LightWeight Filter", "Filter Driver", "Packet Scheduler", "WFP Native MAC Layer",
                   "WFP 802.3 MAC Layer", "Native WiFi Filter", "Virtual WiFi Filter", "Npcap Packet Driver",
                   "Microsoft Kernel Debug", "WAN Miniport", "Teredo Tunneling", "6to4 Adapter", "ISATAP",
                   "Wi-Fi Direct Virtual Adapter") ||
               // Generic NDIS filter instance naming: "<adapter>-<filter name>-0000"
               (combined.Contains("Filter", StringComparison.OrdinalIgnoreCase) &&
                (EndsWithFilterInstanceSuffix(name) || EndsWithFilterInstanceSuffix(description)));
    }

    private static bool EndsWithFilterInstanceSuffix(string? value)
    {
        string v = (value ?? string.Empty).Trim();
        return v.Length > 5 && v[^5] == '-' && v[^4..].All(char.IsAsciiDigit);
    }

    public static string MapOperationalStatus(OperationalStatus status) => status switch
    {
        OperationalStatus.Up => "Connected",
        OperationalStatus.Down => "Disconnected",
        OperationalStatus.Dormant => "Dormant",
        OperationalStatus.NotPresent => "Not Present",
        OperationalStatus.LowerLayerDown => "Disconnected",
        OperationalStatus.Testing => "Testing",
        _ => "Unknown"
    };

    public static (string Ipv4List, string Ipv6List) SplitIpVersions(IEnumerable<string> addresses)
    {
        var v4 = new List<string>();
        var v6 = new List<string>();
        foreach (string raw in addresses)
        {
            string s = raw.Trim();
            if (string.IsNullOrWhiteSpace(s)) continue;
            if (s.Contains(':'))
            {
                if (!v6.Contains(s, StringComparer.OrdinalIgnoreCase)) v6.Add(s);
            }
            else if (s.Contains('.'))
            {
                if (!v4.Contains(s, StringComparer.OrdinalIgnoreCase)) v4.Add(s);
            }
        }
        return (string.Join(", ", v4), string.Join(", ", v6));
    }

    public static string FormatMacAddress(string? rawMac)
    {
        if (string.IsNullOrWhiteSpace(rawMac)) return string.Empty;
        string hex = rawMac.Trim().Replace(":", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal);
        if (hex.Length != 12) return rawMac.Trim();
        return string.Join(":", Enumerable.Range(0, 6).Select(i => hex.Substring(i * 2, 2).ToUpperInvariant()));
    }

    private static bool ContainsAny(string haystack, params string[] needles)
    {
        foreach (string needle in needles)
        {
            if (haystack.Contains(needle, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
