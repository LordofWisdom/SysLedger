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
        "unknown"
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

    public static bool IsCustomBuiltSystem(string? rawManufacturer, string? rawModel)
    {
        bool mfgPlaceholder = IsOemPlaceholder(rawManufacturer);
        bool modelPlaceholder = IsOemPlaceholder(rawModel);
        if (mfgPlaceholder || modelPlaceholder)
        {
            return true;
        }

        // Retail motherboard brands used in custom-built desktops typically expose "System Product Name" or "MS-xxxx"
        if (!string.IsNullOrWhiteSpace(rawModel) &&
            (rawModel.Contains("System Product", StringComparison.OrdinalIgnoreCase) ||
             rawModel.Contains("All Series", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return false;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiSpaceRegex();

    [GeneratedRegex(@"^[0-9A-Fa-f]{4,8}$")]
    private static partial Regex HexOnlyRegex();
}
