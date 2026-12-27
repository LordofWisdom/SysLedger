using System.Globalization;
using System.Text.RegularExpressions;

namespace ITDeviceReporting.Core.Models;

/// <summary>
/// Indicates the verification confidence of a collected inventory, peripheral, security, or telemetry value.
/// </summary>
public enum DataReliability
{
    /// <summary>Directly verified from an authoritative hardware, firmware, or OS source.</summary>
    Verified = 0,

    /// <summary>Derived from a secondary OS/PnP/registry indicator (e.g. non-admin fallback).</summary>
    Supported = 1,

    /// <summary>Raw value is generic, ambiguous, or lacks hardware-level identification.</summary>
    Unverified = 2,

    /// <summary>Sensor, interface, or privilege level did not allow reading this value.</summary>
    Unavailable = 3,

    /// <summary>Multiple sources returned contradictory values.</summary>
    Conflicting = 4
}

public sealed class VerifiedField
{
    public string Value { get; set; } = string.Empty;
    public DataReliability Reliability { get; set; } = DataReliability.Unavailable;
    public string Source { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
}

/// <summary>
/// Validates hardware/firmware strings against OEM placeholders, generic inbox driver names,
/// and raw JEDEC hex codes so unreliable values are never presented as verified hardware data.
/// </summary>
public static partial class HardwareValueValidator
{
    private static readonly HashSet<string> OemPlaceholders = new(StringComparer.OrdinalIgnoreCase)
    {
        "to be filled by o.e.m.",
        "to be filled by oem",
        "default string",
        "system product name",
        "system manufacturer",
        "system version",
        "system serial number",
        "base board product",
        "base board serial number",
        "chassis serial number",
        "chassis manufacturer",
        "asset tag",
        "not specified",
        "not applicable",
        "not available",
        "none",
        "n/a",
        "na",
        "tbd",
        "unknown",
        "oem",
        "invalid",
        "empty",
        "0",
        "0000",
        "00000000",
        "123456789",
        "0123456789",
        "ffffffff",
        "00000000-0000-0000-0000-000000000000",
        "ffffffff-ffff-ffff-ffff-ffffffffffff",
        "03000200-0400-0500-0006-000700080009"
    };

    private static readonly HashSet<string> GenericDriverNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "hid keyboard device",
        "hid-compliant mouse",
        "hid-compliant consumer control device",
        "hid-compliant vendor-defined device",
        "hid-compliant system controller",
        "standard ps/2 keyboard",
        "ps/2 compatible mouse",
        "microsoft ac adapter",
        "microsoft acpi-compliant control method battery",
        "generic pnp monitor",
        "generic non-pnp monitor",
        "generic monitor",
        "integrated monitor",
        "usb input device",
        "usb composite device",
        "usb video device",
        "usb audio device",
        "usb mass storage device",
        "composite bus enumerator",
        "i2c hid device",
        "intel(r) hid event filter",
        "converted portable device control device"
    };

    private static readonly HashSet<string> GenericDriverManufacturers = new(StringComparer.OrdinalIgnoreCase)
    {
        "microsoft",
        "(standard keyboards)",
        "(standard monitor types)",
        "(standard disk drives)",
        "(standard system devices)",
        "(standard usb host controller)",
        "(standard display types)",
        "(standard cd-rom drives)",
        "(standard mouse)",
        "(generic usb hub)",
        "generic",
        "standard",
        "compatible",
        "unknown",
        "nvme",
        "scsi",
        "ata",
        "sata",
        "ide",
        "raid",
        "usb"
    };

    private static readonly Dictionary<string, string> JedecRamVendors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["0198"] = "Kingston",
        ["802C"] = "Micron Technology",
        ["2C00"] = "Micron Technology",
        ["029E"] = "Corsair",
        ["80AD"] = "SK Hynix",
        ["AD00"] = "SK Hynix",
        ["80CE"] = "Samsung",
        ["CE00"] = "Samsung",
        ["04CB"] = "ADATA",
        ["859B"] = "Crucial",
        ["8551"] = "Qimonda",
        ["02FE"] = "Elpida",
        ["04EF"] = "Team Group",
        ["014F"] = "Transcend",
        ["830B"] = "Nanya",
        ["04CD"] = "G.Skill",
        ["059B"] = "Crucial",
        ["0215"] = "Corsair",
        ["03DA"] = "G.Skill",
        ["869D"] = "Patriot",
        ["06C1"] = "Lexar",
        ["0763"] = "Klevv"
    };

    public static bool IsOemPlaceholder(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return true;
        string s = MultiSpaceRegex().Replace(value.Trim(), " ");
        if (OemPlaceholders.Contains(s)) return true;

        // Strings consisting solely of repeated punctuation/zeros/F's (e.g. "000000", "-----", "FFFF")
        string compact = s.Replace("-", string.Empty).Replace("_", string.Empty).Replace(" ", string.Empty);
        if (compact.Length == 0) return true;
        if (compact.Length >= 4 && compact.All(c => c == compact[0])) return true;
        if (s.Contains("to be filled", StringComparison.OrdinalIgnoreCase)) return true;
        if (s.Contains("default string", StringComparison.OrdinalIgnoreCase)) return true;

        return false;
    }

    public static string CleanOrEmpty(string? value)
    {
        if (IsOemPlaceholder(value)) return string.Empty;
        return MultiSpaceRegex().Replace(value!.Trim(), " ");
    }

    /// <summary>
    /// The serial number printed on the disk. For NVMe disks Windows gives an identifier of the storage area
    /// ("0000_0000_..._0001.") as SerialNumber; the number of the disk itself is in AdapterSerialNumber, filled up with
    /// spaces and followed by "_0000". Microsoft does not document that field, so any other form is ignored. On other
    /// buses it can belong to the controller.
    /// </summary>
    public static string ResolveDiskSerial(string busType, string? windowsSerial, string? adapterSerial)
    {
        if (busType == "NVMe" && NvmeAdapterSerialRegex().Match(adapterSerial ?? string.Empty) is { Success: true } match)
        {
            string serial = CleanOrEmpty(match.Groups[1].Value);
            if (serial.Length > 0) return serial;
        }

        return CleanOrEmpty(windowsSerial);
    }

    public static bool IsGenericDriverName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return true;
        string s = MultiSpaceRegex().Replace(value.Trim(), " ");
        if (GenericDriverNames.Contains(s)) return true;
        if (s.StartsWith("(", StringComparison.Ordinal) && s.EndsWith(")", StringComparison.Ordinal)) return true;
        return false;
    }

    public static bool IsGenericDriverManufacturer(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return true;
        string s = MultiSpaceRegex().Replace(value.Trim(), " ");
        if (GenericDriverManufacturers.Contains(s)) return true;
        if (s.StartsWith("(", StringComparison.Ordinal) && s.EndsWith(")", StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>
    /// Resolves a RAM manufacturer string: decodes JEDEC hex IDs, strips OEM placeholders,
    /// and rejects undecodable raw hex codes rather than displaying garbage.
    /// </summary>
    public static string NormalizeRamManufacturer(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        string trimmed = MultiSpaceRegex().Replace(raw.Trim(), " ");
        string hexCandidate = trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? trimmed[2..]
            : trimmed;

        if (JedecRamVendors.TryGetValue(hexCandidate, out string? decoded))
        {
            return decoded;
        }

        // Normalize common vendor spellings
        if (trimmed.Equals("HYNIX", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("Hynix Semiconductor", StringComparison.OrdinalIgnoreCase))
        {
            return "SK Hynix";
        }

        if (trimmed.Equals("Micron", StringComparison.OrdinalIgnoreCase))
        {
            return "Micron Technology";
        }

        if (IsOemPlaceholder(trimmed)) return string.Empty;

        // Pure hex strings (e.g., "0420", "86F1") that are not in the verified JEDEC table -> do not emit raw hex
        if (HexOnlyRegex().IsMatch(hexCandidate))
        {
            return string.Empty;
        }

        return trimmed;
    }

    public static string? DetectVirtualizationPlatform(string? manufacturer, string? model, string? biosVersion)
    {
        string combined = $"{manufacturer} {model} {biosVersion}";
        if (string.IsNullOrWhiteSpace(combined)) return null;

        if (combined.Contains("VMware", StringComparison.OrdinalIgnoreCase)) return "VMware";
        if (combined.Contains("VirtualBox", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("innotek", StringComparison.OrdinalIgnoreCase)) return "VirtualBox";
        if (combined.Contains("Virtual Machine", StringComparison.OrdinalIgnoreCase) &&
            combined.Contains("Microsoft", StringComparison.OrdinalIgnoreCase)) return "Hyper-V";
        if (combined.Contains("QEMU", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("KVM", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("Bochs", StringComparison.OrdinalIgnoreCase)) return "QEMU / KVM";
        if (combined.Contains("Parallels", StringComparison.OrdinalIgnoreCase)) return "Parallels";
        if (combined.Contains("Xen", StringComparison.OrdinalIgnoreCase)) return "Xen";
        if (combined.Contains("Google Compute Engine", StringComparison.OrdinalIgnoreCase)) return "Google Compute Engine";
        if (combined.Contains("Amazon EC2", StringComparison.OrdinalIgnoreCase)) return "Amazon EC2";

        return null;
    }

    public static bool IsCustomBuiltSystem(
        string? rawManufacturer,
        string? rawModel,
        string? motherboard = null,
        string? systemSerial = null)
    {
        bool mfgPlaceholder = IsOemPlaceholder(rawManufacturer);
        bool modelPlaceholder = IsOemPlaceholder(rawModel);
        if (mfgPlaceholder || modelPlaceholder)
        {
            return true;
        }

        // Retail motherboard brands used in custom-built desktops typically expose "System Product Name", "All Series", or "MS-xxxx"
        if (!string.IsNullOrWhiteSpace(rawModel))
        {
            string trimmedModel = rawModel.Trim();
            if (trimmedModel.Contains("System Product", StringComparison.OrdinalIgnoreCase) ||
                trimmedModel.Contains("All Series", StringComparison.OrdinalIgnoreCase) ||
                RetailBoardModelRegex().IsMatch(trimmedModel))
            {
                return true;
            }
        }

        // Retail desktop motherboard vendor with missing/placeholder system serial (as opposed to serialized OEM laptops/desktops)
        if (IsOemPlaceholder(systemSerial))
        {
            string vendorScope = $"{rawManufacturer} {motherboard}";
            if (vendorScope.Contains("Micro-Star International", StringComparison.OrdinalIgnoreCase) ||
                vendorScope.Contains("ASUSTeK", StringComparison.OrdinalIgnoreCase) ||
                vendorScope.Contains("Gigabyte Technology", StringComparison.OrdinalIgnoreCase) ||
                vendorScope.Contains("ASRock", StringComparison.OrdinalIgnoreCase) ||
                vendorScope.Contains("BIOSTAR", StringComparison.OrdinalIgnoreCase) ||
                vendorScope.Contains("EVGA", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static readonly (string Token, string CanonicalVendor)[] KnownDiskVendors =
    [
        ("KIOXIA", "KIOXIA"), ("Samsung", "Samsung"), ("Western Digital", "Western Digital"),
        ("WDC", "Western Digital"), ("WD", "Western Digital"), ("Kingston", "Kingston"),
        ("Crucial", "Crucial"), ("Micron", "Micron"), ("SK hynix", "SK hynix"),
        ("Hynix", "SK hynix"), ("Intel", "Intel"), ("Solidigm", "Solidigm"),
        ("Seagate", "Seagate"), ("Toshiba", "Toshiba"), ("SanDisk", "SanDisk"),
        ("ADATA", "ADATA"), ("Corsair", "Corsair"), ("Sabrent", "Sabrent"),
        ("Lexar", "Lexar"), ("Transcend", "Transcend"), ("Phison", "Phison"),
        ("YMTC", "YMTC"), ("PNY", "PNY"), ("TeamGroup", "TeamGroup"),
        ("HGST", "HGST"), ("Hitachi", "HGST / Hitachi"), ("Maxtor", "Maxtor"),
        ("Apacer", "Apacer"), ("Patriot", "Patriot"), ("Gigabyte", "Gigabyte"),
        ("MSI", "MSI"), ("ASUS", "ASUS")
    ];

    /// <summary>
    /// Infers a verified storage vendor from known model tokens or hardware model-code prefixes
    /// when Windows returns an empty or generic bus label (e.g. "NVMe", "(Standard disk drives)").
    /// </summary>
    public static string InferVerifiedDiskVendor(string? model)
    {
        if (string.IsNullOrWhiteSpace(model)) return string.Empty;
        string trimmed = model.Trim();
        foreach ((string token, string canonical) in KnownDiskVendors)
        {
            if (ContainsWholeWordIgnoreCase(trimmed, token))
            {
                return canonical;
            }
        }

        if (DiskSeagateRegex().IsMatch(trimmed)) return "Seagate";
        if (DiskWdRegex().IsMatch(trimmed)) return "Western Digital";
        if (DiskSamsungRegex().IsMatch(trimmed)) return "Samsung";
        if (DiskHynixRegex().IsMatch(trimmed)) return "SK hynix";
        if (DiskKioxiaRegex().IsMatch(trimmed)) return "KIOXIA";
        if (DiskToshibaRegex().IsMatch(trimmed)) return "Toshiba";
        if (DiskCrucialRegex().IsMatch(trimmed)) return "Crucial";
        if (DiskMicronRegex().IsMatch(trimmed)) return "Micron";
        if (DiskKingstonRegex().IsMatch(trimmed)) return "Kingston";
        if (DiskIntelRegex().IsMatch(trimmed)) return "Intel";

        return string.Empty;
    }

    /// <summary>
    /// Normalizes Windows Uninstall registry InstallDate strings into ISO-8601 (yyyy-MM-dd)
    /// and discards malformed or impossible date strings.
    /// </summary>
    public static string NormalizeInstallDate(string? rawDate)
    {
        if (string.IsNullOrWhiteSpace(rawDate)) return string.Empty;
        string trimmed = rawDate.Trim();

        if (trimmed.Length == 8 && trimmed.All(char.IsDigit) &&
            DateTime.TryParseExact(trimmed, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dtCompact))
        {
            return dtCompact.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        string[] formats = ["yyyy-MM-dd", "yyyy/MM/dd", "MM/dd/yyyy", "dd.MM.yyyy", "dd/MM/yyyy"];
        if (DateTime.TryParseExact(trimmed, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dtParsed))
        {
            return dtParsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        return string.Empty;
    }

    private static bool ContainsWholeWordIgnoreCase(string text, string word)
    {
        int start = 0;
        while (start < text.Length)
        {
            int idx = text.IndexOf(word, start, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return false;
            bool leftOk = idx == 0 || !char.IsLetterOrDigit(text[idx - 1]);
            int end = idx + word.Length;
            bool rightOk = end >= text.Length || !char.IsLetterOrDigit(text[end]);
            if (leftOk && rightOk) return true;
            start = idx + 1;
        }
        return false;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiSpaceRegex();

    [GeneratedRegex(@"^[0-9A-Fa-f]{4,8}$")]
    private static partial Regex HexOnlyRegex();

    [GeneratedRegex(@"^MS-[0-9A-Z]{4}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RetailBoardModelRegex();

    [GeneratedRegex(@"^ST\d{3,4}[A-Z]{2}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DiskSeagateRegex();

    [GeneratedRegex(@"^WD\d{2,4}[A-Z]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DiskWdRegex();

    [GeneratedRegex(@"^MZ[A-Z0-9]{4,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DiskSamsungRegex();

    [GeneratedRegex(@"^(HFM\d|HFS\d|BC\d{3})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DiskHynixRegex();

    [GeneratedRegex(@"^(KBG\d|KXG\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DiskKioxiaRegex();

    [GeneratedRegex(@"^(DT01A|MQ01A|HDWD)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DiskToshibaRegex();

    [GeneratedRegex(@"^CT\d{3,4}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DiskCrucialRegex();

    [GeneratedRegex(@"^MTFD", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DiskMicronRegex();

    [GeneratedRegex(@"^(SA400|SNV2|SKC\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DiskKingstonRegex();

    [GeneratedRegex(@"^(SSDPE|SSDSC)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DiskIntelRegex();

    // An NVMe serial number has at most 20 characters.
    [GeneratedRegex(@"^\s*(\S{4,20})\s*_[0-9A-Fa-f]{4}$")]
    private static partial Regex NvmeAdapterSerialRegex();
}
