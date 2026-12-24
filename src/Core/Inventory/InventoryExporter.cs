using System.Globalization;
using System.Text;
using System.Text.Json;
using ITDeviceReporting.Core.Handover;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.Core.Inventory;

public sealed class InventoryExportResult
{
    public string SnipeItCsvPath { get; set; } = string.Empty;
    public string JsonPath { get; set; } = string.Empty;
    public int DeviceCount { get; set; }
    public int ReportsRead { get; set; }
    public List<string> Skipped { get; } = [];
}

[Flags]
public enum InventoryExportFormat
{
    None = 0,
    SnipeIt = 1,
    Json = 2,
    Both = SnipeIt | Json
}

/// <summary>
/// Offline inventory export: turns saved SysLedger JSON reports into one file other systems can import.
/// The app never talks to Snipe-IT; the administrator uploads the CSV in Snipe-IT's own importer.
/// Column names follow https://snipe-it.readme.io/docs/importing-assets (checked 2026-12-21).
/// One row per device: when several reports describe the same device, the newest one wins.
/// </summary>
public static class InventoryExporter
{
    public const string JsonSchemaId = "sysledger.inventory.v1";
    public const string DefaultSnipeItStatus = "Ready to Deploy";

    public static readonly IReadOnlyList<string> SnipeItColumns =
    [
        "Asset Tag", "Name", "Serial", "Model Name", "Model Number", "Manufacturer", "Category", "Status", "Company",
        "Full Name", "Notes"
    ];

    /// <summary>One folder without read permission must not stop the export of the others.</summary>
    private static readonly EnumerationOptions Recursive = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.System,
        MaxRecursionDepth = 16,
    };

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>Report JSON files under <paramref name="sourceDirectory"/> (recursive), newest report per device.</summary>
    public static List<FullDeviceReport> LoadReports(string sourceDirectory, ICollection<string>? skipped = null)
    {
        var reports = new List<FullDeviceReport>();
        if (!Directory.Exists(sourceDirectory)) return reports;

        foreach (string file in Directory.EnumerateFiles(sourceDirectory, "*.json", Recursive))
        {
            string name = Path.GetFileName(file);
            if (name.EndsWith(HandoverLedger.RecordSuffix, StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Reports_Index.json", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("sysledger_inventory_", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            FullDeviceReport? r = ReportDiffService.TryLoadJsonReport(file);
            if (r is null || (string.IsNullOrWhiteSpace(r.Core.ComputerName) && string.IsNullOrWhiteSpace(r.ComputerName)))
            {
                skipped?.Add(name);
                continue;
            }

            reports.Add(r);
        }

        return reports;
    }

    /// <summary>Newest report per device (key: verified serial, otherwise computer name).</summary>
    public static List<FullDeviceReport> LatestPerDevice(IEnumerable<FullDeviceReport> reports)
    {
        ArgumentNullException.ThrowIfNull(reports);
        return reports
            .GroupBy(DeviceKey, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(r => r.GeneratedAt).First())
            .OrderBy(r => DeviceName(r), StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static InventoryExportResult Export(
        string sourceDirectory,
        string outputDirectory,
        InventoryExportFormat format,
        string? snipeItStatus = null,
        DateTimeOffset? now = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);

        var skipped = new List<string>();
        List<FullDeviceReport> all = LoadReports(sourceDirectory, skipped);
        InventoryExportResult result = Export(all, outputDirectory, format, snipeItStatus, now);
        result.Skipped.AddRange(skipped);
        return result;
    }

    /// <summary>Exports the given reports (for example the ones selected in the Report Center).</summary>
    public static InventoryExportResult Export(
        IReadOnlyCollection<FullDeviceReport> reports,
        string outputDirectory,
        InventoryExportFormat format,
        string? snipeItStatus = null,
        DateTimeOffset? now = null)
    {
        ArgumentNullException.ThrowIfNull(reports);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);

        var result = new InventoryExportResult { ReportsRead = reports.Count };
        List<FullDeviceReport> devices = LatestPerDevice(reports);
        result.DeviceCount = devices.Count;

        DateTimeOffset stamp = now ?? DateTimeOffset.Now;
        string suffix = stamp.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture);
        Directory.CreateDirectory(outputDirectory);

        if (format.HasFlag(InventoryExportFormat.SnipeIt))
        {
            result.SnipeItCsvPath = PathSecurity.SafeCombine(outputDirectory, $"sysledger_snipeit_{suffix}.csv");
            PathSecurity.AtomicWriteAllText(result.SnipeItCsvPath, BuildSnipeItCsv(devices, snipeItStatus), new UTF8Encoding(true));
        }

        if (format.HasFlag(InventoryExportFormat.Json))
        {
            result.JsonPath = PathSecurity.SafeCombine(outputDirectory, $"sysledger_inventory_{suffix}.json");
            PathSecurity.AtomicWriteAllText(result.JsonPath, BuildInventoryJson(devices, stamp), new UTF8Encoding(false));
        }

        return result;
    }

    public static string BuildSnipeItCsv(IEnumerable<FullDeviceReport> devices, string? status = null)
    {
        ArgumentNullException.ThrowIfNull(devices);
        string statusLabel = string.IsNullOrWhiteSpace(status) ? DefaultSnipeItStatus : status.Trim();
        var sb = new StringBuilder();
        AppendRow(sb, SnipeItColumns);

        foreach (FullDeviceReport r in devices)
        {
            CorporateHandoverMetadata h = r.Handover ?? new CorporateHandoverMetadata();
            AppendRow(sb,
            [
                Real(h.AssetTag),
                Real(DeviceName(r)),
                Real(HandoverItemBuilder.ResolveSystemSerial(r.Core)),
                Real(HardwareValueValidator.CleanOrEmpty(r.Core.Model)),
                Real(HardwareValueValidator.CleanOrEmpty(r.Core.SystemSku)),
                Real(HardwareValueValidator.CleanOrEmpty(r.Core.Manufacturer)),
                Category(r),
                statusLabel,
                Real(h.OrganizationName),
                // K3 (owner, 2026-12-21): person name included, but never from a masked report.
                r.IsMasked ? string.Empty : Real(h.AssignedTo),
                $"SysLedger report {r.Files.ReportId} ({r.GeneratedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)})".Trim(),
            ]);
        }

        return sb.ToString();
    }

    public static string BuildInventoryJson(IEnumerable<FullDeviceReport> devices, DateTimeOffset generatedAt)
    {
        ArgumentNullException.ThrowIfNull(devices);
        var doc = new InventoryDocument
        {
            Schema = JsonSchemaId,
            GeneratedAt = generatedAt,
            AppVersion = AppInfo.Version,
            Devices = devices.Select(ToDevice).ToList(),
        };
        return JsonSerializer.Serialize(doc, JsonOptions);
    }

    private static InventoryDevice ToDevice(FullDeviceReport r)
    {
        CoreInventoryData c = r.Core;
        CorporateHandoverMetadata h = r.Handover ?? new CorporateHandoverMetadata();
        return new InventoryDevice
        {
            ComputerName = DeviceName(r),
            DeviceType = HandoverItemBuilder.ResolveDeviceItemType(c.DeviceType, c.IsVirtualMachine).ToString(),
            Manufacturer = HardwareValueValidator.CleanOrEmpty(c.Manufacturer),
            Model = HardwareValueValidator.CleanOrEmpty(c.Model),
            Sku = HardwareValueValidator.CleanOrEmpty(c.SystemSku),
            SerialNumber = Real(HandoverItemBuilder.ResolveSystemSerial(c)),
            SerialStatus = c.SerialVerification.Status.ToString(),
            OperatingSystem = c.OsSummary,
            Cpu = c.CpuName,
            RamGb = c.TotalRamGb,
            AssetTag = Real(h.AssetTag),
            Organization = Real(h.OrganizationName),
            Department = Real(h.Department),
            AssignedTo = r.IsMasked ? string.Empty : Real(h.AssignedTo),
            IsMasked = r.IsMasked,
            ReportId = r.Files.ReportId,
            ReportGeneratedAt = r.GeneratedAt,
            Monitors = (r.Peripherals?.Monitors ?? [])
                .Where(m => !m.IsInternal)
                .Select(m => new InventoryMonitor
                {
                    Manufacturer = HardwareValueValidator.CleanOrEmpty(m.Manufacturer),
                    Model = HardwareValueValidator.CleanOrEmpty(m.Model),
                    SerialNumber = Real(HardwareValueValidator.CleanOrEmpty(m.SerialNumber)),
                })
                .ToList(),
        };
    }

    private static string DeviceKey(FullDeviceReport r)
    {
        string serial = Real(HandoverItemBuilder.ResolveSystemSerial(r.Core));
        return serial.Length > 0 ? "S:" + serial : "N:" + DeviceName(r);
    }

    private static string DeviceName(FullDeviceReport r) =>
        !string.IsNullOrWhiteSpace(r.Core.ComputerName) ? r.Core.ComputerName.Trim() : r.ComputerName.Trim();

    private static string Category(FullDeviceReport r) =>
        HandoverItemBuilder.ResolveDeviceItemType(r.Core.DeviceType, r.Core.IsVirtualMachine) switch
        {
            HandoverItemType.Other => r.Core.IsVirtualMachine ? "Virtual Machine" : "Computer",
            var t => t.ToString(),
        };

    /// <summary>A masked value ("***") is not real data: written as empty so it never becomes a fake serial or name.</summary>
    private static string Real(string? value)
    {
        string v = (value ?? string.Empty).Trim();
        return v.Contains(SensitiveDataMasker.MaskedToken, StringComparison.Ordinal) ? string.Empty : v;
    }

    private static void AppendRow(StringBuilder sb, IEnumerable<string> values)
    {
        sb.Append(string.Join(',', values.Select(SafeTextEncoder.CsvEscape)));
        sb.Append("\r\n");
    }

    private sealed class InventoryDocument
    {
        public string Schema { get; set; } = string.Empty;
        public DateTimeOffset GeneratedAt { get; set; }
        public string AppVersion { get; set; } = string.Empty;
        public List<InventoryDevice> Devices { get; set; } = [];
    }

    private sealed class InventoryDevice
    {
        public string ComputerName { get; set; } = string.Empty;
        public string DeviceType { get; set; } = string.Empty;
        public string Manufacturer { get; set; } = string.Empty;
        public string Model { get; set; } = string.Empty;
        public string Sku { get; set; } = string.Empty;
        public string SerialNumber { get; set; } = string.Empty;
        public string SerialStatus { get; set; } = string.Empty;
        public string OperatingSystem { get; set; } = string.Empty;
        public string Cpu { get; set; } = string.Empty;
        public double RamGb { get; set; }
        public string AssetTag { get; set; } = string.Empty;
        public string Organization { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public string AssignedTo { get; set; } = string.Empty;
        public bool IsMasked { get; set; }
        public string ReportId { get; set; } = string.Empty;
        public DateTimeOffset ReportGeneratedAt { get; set; }
        public List<InventoryMonitor> Monitors { get; set; } = [];
    }

    private sealed class InventoryMonitor
    {
        public string Manufacturer { get; set; } = string.Empty;
        public string Model { get; set; } = string.Empty;
        public string SerialNumber { get; set; } = string.Empty;
    }
}
