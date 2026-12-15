using System.Text.RegularExpressions;
using ITDeviceReporting.Core.Models;

namespace ITDeviceReporting.Core.Services;

/// <summary>
/// Redacts personally identifiable and asset-identifying fields (serial numbers, UUID, MAC, IPv4, usernames)
/// when generating shareable masked reports (--mask / Settings toggle), while preserving technical diagnostics.
/// </summary>
public static partial class SensitiveDataMasker
{
    public static void Apply(FullDeviceReport report)
    {
        report.IsMasked = true;
        report.TargetUser = MaskUser(report.TargetUser);

        CoreInventoryData c = report.Core;
        c.ActiveUser = MaskUser(c.ActiveUser);
        c.SerialNumber = MaskIdentifier(c.SerialNumber);
        c.SystemUuid = MaskUuid(c.SystemUuid);

        foreach (PhysicalDiskInfo disk in c.PhysicalDisks)
        {
            disk.SerialNumber = MaskIdentifier(disk.SerialNumber);
        }

        foreach (NetworkAdapterInfo net in c.NetworkAdapters)
        {
            net.MacAddress = MaskMac(net.MacAddress);
            net.IpAddresses = MaskIpList(net.IpAddresses);
            net.DefaultGateway = MaskIpList(net.DefaultGateway);
            net.DnsServers = MaskIpList(net.DnsServers);
        }

        foreach (KeyValuePair<string, string> kv in c.StandardFields.ToList())
        {
            // Rebuild standard fields safely where serial/uuid/user/ip/mac appear
            string maskedVal = kv.Value;
            if (!string.IsNullOrWhiteSpace(maskedVal))
            {
                maskedVal = MacRegex().Replace(maskedVal, m => MaskMac(m.Value));
                maskedVal = Ipv4Regex().Replace(maskedVal, m => MaskIpv4(m.Value));
                maskedVal = UuidRegex().Replace(maskedVal, m => MaskUuid(m.Value));
            }
            int idx = c.StandardFields.IndexOf(kv);
            if (idx >= 0)
            {
                c.StandardFields[idx] = new KeyValuePair<string, string>(kv.Key, maskedVal);
            }
        }

        if (report.Peripherals is not null)
        {
            foreach (PeripheralDevice p in report.Peripherals.PowerAndDocks
                .Concat(report.Peripherals.Keyboards)
                .Concat(report.Peripherals.Mice)
                .Concat(report.Peripherals.OtherPeripherals)
                .Concat(report.Peripherals.DisconnectedRegistered))
            {
                if (!string.IsNullOrWhiteSpace(p.SerialNumber) && !p.SerialNumber.Contains(' '))
                {
                    p.SerialNumber = MaskIdentifier(p.SerialNumber);
                }
            }

            foreach (MonitorDetail m in report.Peripherals.Monitors)
            {
                if (!string.IsNullOrWhiteSpace(m.SerialNumber) && !m.SerialNumber.Contains(' '))
                {
                    m.SerialNumber = MaskIdentifier(m.SerialNumber);
                }
            }
        }

        if (report.Telemetry is not null)
        {
            report.Telemetry.TestedGateway = MaskIpList(report.Telemetry.TestedGateway);
            report.Telemetry.TestedDnsServer = MaskIpList(report.Telemetry.TestedDnsServer);
        }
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
        return Ipv4Regex().Replace(value, m => MaskIpv4(m.Value));
    }

    public static string MaskIpv4(string ip)
    {
        string[] octets = ip.Split('.');
        if (octets.Length != 4) return "*.*.*.*";
        return $"{octets[0]}.{octets[1]}.*.*";
    }

    [GeneratedRegex(@"\b(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b")]
    private static partial Regex MacRegex();

    [GeneratedRegex(@"\b(?:\d{1,3}\.){3}\d{1,3}\b")]
    private static partial Regex Ipv4Regex();

    [GeneratedRegex(@"\b[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\b")]
    private static partial Regex UuidRegex();
}
