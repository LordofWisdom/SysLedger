using System.Text;

namespace ITDeviceReporting.DataCollection;

public static class EdidHelper
{
    private static readonly Dictionary<string, string> EdidVendors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DEL"] = "Dell",
        ["HWP"] = "HP",
        ["LEN"] = "Lenovo",
        ["SAM"] = "Samsung",
        ["GSM"] = "LG",
        ["ACI"] = "ASUS",
        ["AUS"] = "ASUS",
        ["ACR"] = "Acer",
        ["BNQ"] = "BenQ",
        ["PHL"] = "Philips",
        ["MSI"] = "MSI",
        ["AOC"] = "AOC",
        ["VSC"] = "ViewSonic",
        ["APP"] = "Apple",
        ["SHP"] = "Sharp",
        ["AUO"] = "AU Optronics",
        ["BOE"] = "BOE",
        ["LGD"] = "LG Display",
        ["CMN"] = "Innolux",
        ["SDC"] = "Samsung Display",
        ["IVM"] = "Iiyama",
        ["NEC"] = "NEC",
        ["ENC"] = "EIZO",
        ["HPN"] = "HP",
        ["GGL"] = "Google"
    };

    private static readonly Dictionary<string, string> UsbVendors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["046D"] = "Logitech",
        ["045E"] = "Microsoft",
        ["413C"] = "Dell",
        ["03F0"] = "HP",
        ["17EF"] = "Lenovo",
        ["05AC"] = "Apple",
        ["1532"] = "Razer",
        ["1B1C"] = "Corsair",
        ["1038"] = "SteelSeries",
        ["046A"] = "Cherry",
        ["0951"] = "Kingston / HyperX",
        ["0781"] = "SanDisk",
        ["090C"] = "Silicon Motion",
        ["04E8"] = "Samsung",
        ["1058"] = "Western Digital",
        ["0BC2"] = "Seagate",
        ["0BDA"] = "Realtek",
        ["8087"] = "Intel",
        ["04CA"] = "Lite-On",
        ["0B05"] = "ASUS",
        ["04A9"] = "Canon",
        ["04B8"] = "Epson",
        ["04F9"] = "Brother",
        ["0B0E"] = "Jabra",
        ["047F"] = "Poly / Plantronics",
        ["1395"] = "Sennheiser",
        ["04D9"] = "Holtek",
        ["258A"] = "Sino Wealth",
        ["320F"] = "Wooting / Sonix",
        ["054C"] = "Sony",
        ["093A"] = "PixArt",
        ["09DA"] = "A4Tech / Bloody",
        ["0C45"] = "Microdia / Sonix",
        ["1A2C"] = "China Resource Semico",
        ["25A7"] = "Areson",
        ["1EA7"] = "SHARKOON",
        ["24AE"] = "Rapoo",
        ["3434"] = "Keychron",
        ["12CF"] = "Dexin"
    };

    public static string DecodeUInt16String(object? raw)
    {
        if (raw is ushort[] arr)
        {
            var sb = new StringBuilder(arr.Length);
            foreach (ushort code in arr)
            {
                if (code == 0) break;
                if (code >= 32 && code < 127) sb.Append((char)code);
            }

            return sb.ToString().Trim();
        }

        return string.Empty;
    }

    public static string ResolveVendorName(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return string.Empty;
        return EdidVendors.TryGetValue(code.Trim(), out string? name) ? name : code.Trim();
    }

    public static string ResolveUsbVendor(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return string.Empty;
        int idx = deviceId.IndexOf("VID_", StringComparison.OrdinalIgnoreCase);
        if (idx >= 0 && idx + 8 <= deviceId.Length)
        {
            string vid = deviceId.Substring(idx + 4, 4);
            if (UsbVendors.TryGetValue(vid, out string? name))
            {
                return name;
            }
        }

        return string.Empty;
    }

    /// <summary>
    /// Extracts a genuine hardware serial number from a PnP/USB DeviceID.
    /// Rejects port-generated instance IDs containing '&amp;' and never fabricates serials.
    /// </summary>
    public static string ExtractHardwareSerial(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return string.Empty;
        // Reject Windows Software Device (SWD\MMDEVAPI\...) and virtual/software audio/print endpoints — their instance IDs are OS GUIDs, not hardware serials.
        if (deviceId.StartsWith("SWD\\", StringComparison.OrdinalIgnoreCase) ||
            deviceId.StartsWith("ROOT\\", StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        string[] parts = deviceId.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3) return string.Empty;

        string last = parts[^1].Trim();
        // USBSTOR serials often end with &0
        if (deviceId.StartsWith("USBSTOR\\", StringComparison.OrdinalIgnoreCase) && last.EndsWith("&0", StringComparison.Ordinal))
        {
            last = last[..^2];
        }

        // Port-based Windows-generated instance IDs contain '&', and GUID endpoints contain '{' / '}' -> NOT a real hardware serial
        if (last.Contains('&') || last.Contains('{') || last.Contains('}') || last.Length < 5)
        {
            return string.Empty;
        }

        return last;
    }

    public static string ResolveConnectionType(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return "Unknown";
        if (deviceId.StartsWith("BTHENUM\\", StringComparison.OrdinalIgnoreCase) ||
            deviceId.StartsWith("BTHLE\\", StringComparison.OrdinalIgnoreCase) ||
            deviceId.StartsWith("BTH\\", StringComparison.OrdinalIgnoreCase))
        {
            return "Bluetooth";
        }

        if (deviceId.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase) ||
            deviceId.StartsWith("USBSTOR\\", StringComparison.OrdinalIgnoreCase))
        {
            return "USB";
        }

        if (deviceId.StartsWith("HID\\", StringComparison.OrdinalIgnoreCase))
        {
            return "HID / USB";
        }

        if (deviceId.StartsWith("ACPI\\", StringComparison.OrdinalIgnoreCase))
        {
            return "Internal (ACPI/PS2)";
        }

        if (deviceId.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase))
        {
            return "PCIe / Thunderbolt";
        }

        return "PnP";
    }

    public static string MapVideoOutputTechnology(long techCode, out bool isInternal)
    {
        // D3DKMDT_VOT_OTHER (-1 / 0xFFFFFFFF) and D3DKMDT_VOT_UNINITIALIZED (-2 / 0xFFFFFFFE) are unknown/uninitialized, NEVER internal panels.
        if (techCode < 0 || techCode == 0xFFFFFFFFL || techCode == 0xFFFFFFFEL)
        {
            isInternal = false;
            return "Digital";
        }

        // D3DKMDT_VOT_INTERNAL (0x80000000 exact) represents an internal laptop panel (baseCode == 0 must NOT map to VGA!)
        if (techCode == 0x80000000L)
        {
            isInternal = true;
            return "Internal Panel";
        }

        long baseCode = techCode & 0x7FFFFFFFL;
        // D3DKMDT_VOT_INTERNAL flag (0x80000000), LVDS (6), DisplayPort Embedded / eDP (11), UDI Embedded (13) are internal panels.
        isInternal = (techCode & 0x80000000L) != 0 || baseCode is 6 or 11 or 13;
        return baseCode switch
        {
            0 => isInternal ? "Internal Panel" : "VGA",
            4 => "DVI",
            5 => "HDMI",
            6 => "LVDS (Internal)",
            10 => "DisplayPort",
            11 => "eDP (Internal)",
            13 => "UDI (Internal)",
            15 => "Miracast / Wireless",
            _ => isInternal ? "Internal Panel" : "Digital"
        };
    }

    public static string LocalizeVideoOutputTechnology(string rawConnection, string languageCode)
    {
        if (!languageCode.Equals("tr-TR", StringComparison.OrdinalIgnoreCase))
        {
            return rawConnection;
        }

        return rawConnection switch
        {
            "eDP (Internal)" => "eDP (Dahili)",
            "LVDS (Internal)" => "LVDS (Dahili)",
            "UDI (Internal)" => "UDI (Dahili)",
            "Internal Panel" => "Dahili Panel",
            "Miracast / Wireless" => "Miracast / Kablosuz",
            "Digital" => "Dijital",
            "External" => "Harici",
            _ => rawConnection
        };
    }
}
