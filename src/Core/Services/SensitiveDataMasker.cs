using System.Text.RegularExpressions;
using ITDeviceReporting.Core.Models;

namespace ITDeviceReporting.Core.Services;

/// <summary>
/// Redacts personally identifiable and asset-identifying fields (serial numbers, UUID, MAC, IPv4/IPv6,
/// USB/PnP instance IDs, RAM serials, usernames, user profile paths) when generating shareable masked reports
/// (--mask / Settings toggle), while preserving technical diagnostics.
/// </summary>
public static partial class SensitiveDataMasker
{
    public static void Apply(FullDeviceReport report)
    {
        report.IsMasked = true;

        CoreInventoryData c = report.Core;

        // Capture raw sensitive strings BEFORE redacting so free-text fields (StandardFields, Warnings, Health)
        // can also replace exact literal matches cleanly.
        string rawTargetUser = report.TargetUser ?? string.Empty;
        string rawActiveUser = c.ActiveUser ?? string.Empty;
        string rawSerial = c.SerialNumber ?? string.Empty;
        string rawUuid = c.SystemUuid ?? string.Empty;

        string maskedTargetUser = MaskUser(rawTargetUser);
        string maskedActiveUser = MaskUser(rawActiveUser);
        string maskedSerial = MaskIdentifierIfReal(rawSerial);
        string maskedUuid = MaskUuid(rawUuid);

        report.TargetUser = maskedTargetUser;
        c.ActiveUser = maskedActiveUser;
        c.SerialNumber = maskedSerial;
        c.SystemUuid = maskedUuid;

        if (c.SerialVerification is not null)
        {
            c.SerialVerification.ResolvedSerial = MaskIdentifierIfReal(c.SerialVerification.ResolvedSerial);
            c.SerialVerification.ConflictSummary = MaskFreeText(c.SerialVerification.ConflictSummary, rawActiveUser, maskedActiveUser, rawSerial, maskedSerial);
            foreach (SerialSourceReading src in c.SerialVerification.Sources)
            {
                if (!src.IsPlaceholder)
                {
                    src.RawValue = MaskIdentifierIfReal(src.RawValue);
                    src.CleanedValue = MaskIdentifierIfReal(src.CleanedValue);
                }
            }
        }

        foreach (PhysicalDiskInfo disk in c.PhysicalDisks)
        {
            disk.SerialNumber = MaskIdentifierIfReal(disk.SerialNumber);
        }

        foreach (RamModuleInfo ram in c.RamModules)
        {
            ram.SerialNumber = MaskIdentifierIfReal(ram.SerialNumber);
        }

        foreach (GpuInfo gpu in c.Gpus)
        {
            gpu.PnpDeviceId = MaskDeviceId(gpu.PnpDeviceId);
        }

        foreach (NetworkAdapterInfo net in c.NetworkAdapters)
        {
            net.MacAddress = MaskMac(net.MacAddress);
            net.IpAddresses = MaskIpList(net.IpAddresses);
            net.Ipv4Addresses = MaskIpList(net.Ipv4Addresses);
            net.Ipv6Addresses = MaskIpList(net.Ipv6Addresses);
            net.DefaultGateway = MaskIpList(net.DefaultGateway);
            net.DnsServers = MaskIpList(net.DnsServers);
        }

        foreach (InstalledSoftwareInfo sw in c.InstalledSoftware)
        {
            sw.InstallLocation = MaskUserProfilePaths(sw.InstallLocation);
        }

        c.NetworkSummary = MaskFreeText(c.NetworkSummary, rawActiveUser, maskedActiveUser, rawSerial, maskedSerial);

        for (int i = 0; i < c.StandardFields.Count; i++)
        {
            KeyValuePair<string, string> kv = c.StandardFields[i];
            string val = kv.Value;
            if (!string.IsNullOrWhiteSpace(val))
            {
                if (!string.IsNullOrWhiteSpace(rawActiveUser) &&
                    string.Equals(val.Trim(), rawActiveUser.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    val = maskedActiveUser;
                }
                else if (!string.IsNullOrWhiteSpace(rawTargetUser) &&
                         string.Equals(val.Trim(), rawTargetUser.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    val = maskedTargetUser;
                }
                else if (!string.IsNullOrWhiteSpace(rawSerial) &&
                         string.Equals(val.Trim(), rawSerial.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    val = maskedSerial;
                }
                else if (!string.IsNullOrWhiteSpace(rawUuid) &&
                         string.Equals(val.Trim(), rawUuid.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    val = maskedUuid;
                }
                else
                {
                    val = MaskFreeText(val, rawActiveUser, maskedActiveUser, rawSerial, maskedSerial);
                }
            }

            c.StandardFields[i] = new KeyValuePair<string, string>(kv.Key, val);
        }

        if (report.Peripherals is not null)
        {
            foreach (PeripheralDevice p in report.Peripherals.PowerAndDocks
                .Concat(report.Peripherals.Keyboards)
                .Concat(report.Peripherals.Mice)
                .Concat(report.Peripherals.OtherPeripherals)
                .Concat(report.Peripherals.DisconnectedRegistered))
            {
                p.SerialNumber = MaskIdentifierIfReal(p.SerialNumber);
                p.DeviceId = MaskDeviceId(p.DeviceId);
                p.ContainerId = MaskUuid(p.ContainerId);
            }

            foreach (MonitorDetail m in report.Peripherals.Monitors)
            {
                m.SerialNumber = MaskIdentifierIfReal(m.SerialNumber);
            }
        }

        if (report.Telemetry is not null)
        {
            report.Telemetry.TestedGateway = MaskIpList(report.Telemetry.TestedGateway);
            report.Telemetry.TestedDnsServer = MaskIpList(report.Telemetry.TestedDnsServer);
            foreach (SystemEventRecord ev in report.Telemetry.RecentImportantEvents)
            {
                ev.MessageSummary = MaskFreeText(ev.MessageSummary, rawActiveUser, maskedActiveUser, rawSerial, maskedSerial);
            }
        }

        if (report.Handover is not null)
        {
            report.Handover.AssignedTo = MaskUser(report.Handover.AssignedTo);
            report.Handover.TechnicianName = MaskUser(report.Handover.TechnicianName);
            report.Handover.AssetTag = MaskIdentifierIfReal(report.Handover.AssetTag);
            report.Handover.Notes = MaskFreeText(report.Handover.Notes, rawActiveUser, maskedActiveUser, rawSerial, maskedSerial);
        }

        MaskPostEvaluation(report, rawActiveUser, maskedActiveUser, rawSerial, maskedSerial);
    }

    /// <summary>
    /// Redacts sensitive tokens from Health findings, impact factors, and collection warnings
    /// (called both inside Apply and again after HealthEvaluator.Evaluate as defense-in-depth).
    /// </summary>
    public static void MaskPostEvaluation(
        FullDeviceReport report,
        string? rawUser = null,
        string? maskedUser = null,
        string? rawSerial = null,
        string? maskedSerial = null)
    {
        if (report.Health is not null)
        {
            foreach (HealthFinding f in report.Health.Findings)
            {
                f.CurrentValue = MaskFreeText(f.CurrentValue, rawUser, maskedUser, rawSerial, maskedSerial);
            }

            for (int i = 0; i < report.Health.ImpactFactors.Count; i++)
            {
                report.Health.ImpactFactors[i] = MaskFreeText(report.Health.ImpactFactors[i], rawUser, maskedUser, rawSerial, maskedSerial);
            }
        }

        foreach (CollectionWarning w in report.Warnings)
        {
            w.Reason = MaskFreeText(w.Reason, rawUser, maskedUser, rawSerial, maskedSerial);
        }
    }

    public static string MaskIdentifierIfReal(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? string.Empty;
        string trimmed = value.Trim();
        // Preserve multi-word localized status strings like "Not provided by device" or "Cihaz tarafından sağlanmadı"
        if (trimmed.Contains(' ')) return value;
        return MaskIdentifier(trimmed);
    }

    public static string MaskIdentifier(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? string.Empty;
        string trimmed = value.Trim();
        if (trimmed.Length <= 4) return "****";
        return $"{trimmed[..2]}{new string('*', Math.Min(8, trimmed.Length - 4))}{trimmed[^2..]}";
    }

    public static string MaskUuid(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? string.Empty;
        string trimmed = value.Trim();
        if (trimmed.Length < 12) return "****";
        return $"{trimmed[..4]}****-****-****-****-********{trimmed[^4..]}";
    }

    public static string MaskUser(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? string.Empty;
        int slash = value.IndexOf('\\');
        return slash >= 0 ? $"{value[..slash]}\\***" : "***";
    }

    public static string MaskMac(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? string.Empty;
        string[] parts = value.Split(':', '-');
        if (parts.Length != 6) return "**:**:**:**:**:**";
        char sep = value.Contains('-') ? '-' : ':';
        return $"{parts[0]}{sep}{parts[1]}{sep}**{sep}**{sep}**{sep}{parts[5]}";
    }

    public static string MaskIpList(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? string.Empty;
        string masked = Ipv4Regex().Replace(value, m => MaskIpv4(m.Value));
        masked = Ipv6Regex().Replace(masked, m => MaskIpv6(m.Value));
        return masked;
    }

    public static string MaskIpv4(string ip)
    {
        string[] octets = ip.Split('.');
        if (octets.Length != 4) return "*.*.*.*";
        return $"{octets[0]}.{octets[1]}.*.*";
    }

    public static string MaskIpv6(string ip)
    {
        if (string.IsNullOrWhiteSpace(ip)) return string.Empty;
        int zoneIdx = ip.IndexOf('%');
        string core = zoneIdx >= 0 ? ip[..zoneIdx] : ip;
        string[] parts = core.Split(':');
        if (parts.Length < 3) return "****::****";
        string prefix = !string.IsNullOrEmpty(parts[0])
            ? $"{parts[0]}:{parts[1]}"
            : "::";
        return $"{prefix}:****:****";
    }

    /// <summary>
    /// Preserves hardware class and VID/PID prefix of a PnP/USB DeviceID while redacting the unique instance/serial tail.
    /// Example: USB\VID_046D&amp;PID_C539\5&amp;1A2B3C4D -> USB\VID_046D&amp;PID_C539\****
    /// </summary>
    public static string MaskDeviceId(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return deviceId ?? string.Empty;
        string[] parts = deviceId.Split('\\');
        if (parts.Length >= 3)
        {
            return $"{parts[0]}\\{parts[1]}\\****";
        }

        return MaskIdentifier(deviceId);
    }

    public static string MaskUserProfilePaths(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? string.Empty;
        return UserProfilePathRegex().Replace(value, "$1\\***");
    }

    public static string MaskFreeText(
        string? value,
        string? rawUser = null,
        string? maskedUser = null,
        string? rawSerial = null,
        string? maskedSerial = null)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? string.Empty;

        string result = value;
        result = MacRegex().Replace(result, m => MaskMac(m.Value));
        result = Ipv4Regex().Replace(result, m => MaskIpv4(m.Value));
        result = Ipv6Regex().Replace(result, m => MaskIpv6(m.Value));
        result = UuidRegex().Replace(result, m => MaskUuid(m.Value));
        result = MaskUserProfilePaths(result);

        if (!string.IsNullOrWhiteSpace(rawUser) && rawUser.Length >= 3 && !string.IsNullOrWhiteSpace(maskedUser))
        {
            result = result.Replace(rawUser, maskedUser, StringComparison.OrdinalIgnoreCase);
            int slash = rawUser.IndexOf('\\');
            if (slash >= 0 && slash + 1 < rawUser.Length)
            {
                string shortUser = rawUser[(slash + 1)..];
                if (shortUser.Length >= 4)
                {
                    result = result.Replace($"\\{shortUser}", "\\***", StringComparison.OrdinalIgnoreCase);
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(rawSerial) && rawSerial.Length >= 5 && !rawSerial.Contains(' ') && !string.IsNullOrWhiteSpace(maskedSerial))
        {
            result = result.Replace(rawSerial, maskedSerial, StringComparison.OrdinalIgnoreCase);
        }

        return result;
    }

    [GeneratedRegex(@"\b(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b")]
    private static partial Regex MacRegex();

    [GeneratedRegex(@"\b(?:\d{1,3}\.){3}\d{1,3}\b")]
    private static partial Regex Ipv4Regex();

    // Matches standard compressed and full IPv6 literals (fe80::..., 2001:db8::1, etc.) while avoiding HH:MM:SS timestamps
    [GeneratedRegex(@"(?<![0-9A-Fa-f:])(?:[0-9A-Fa-f]{1,4}:){2,7}[0-9A-Fa-f]{1,4}(?:%[0-9A-Za-z._-]+)?|(?:[0-9A-Fa-f]{1,4}:){1,6}:(?:[0-9A-Fa-f]{1,4}(?::[0-9A-Fa-f]{1,4})*)?(?:%[0-9A-Za-z._-]+)?|::(?:[0-9A-Fa-f]{1,4}:){0,5}[0-9A-Fa-f]{1,4}(?:%[0-9A-Za-z._-]+)?")]
    private static partial Regex Ipv6Regex();

    [GeneratedRegex(@"\b[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\b")]
    private static partial Regex UuidRegex();

    [GeneratedRegex(@"([A-Za-z]:\\Users)\\[^\\/:*?""<>|\r\n]+", RegexOptions.IgnoreCase)]
    private static partial Regex UserProfilePathRegex();
}
