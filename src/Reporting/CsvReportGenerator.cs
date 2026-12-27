using System.Globalization;
using System.Text;
using ITDeviceReporting.Core.Interfaces;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.Reporting;

/// <summary>
/// Generates Excel-compatible UTF-8 BOM CSV reports with formula-injection protection.
/// Uses ';' delimiter for Turkish locale and ',' delimiter for English locale.
/// </summary>
public sealed class CsvReportGenerator : IReportGenerator
{
    public string Extension => ".csv";

    public string Generate(FullDeviceReport report, ILocalizer loc, string outputFilePath)
    {
        using IDisposable culture = ReportCulture.Use(loc);
        string csv = BuildCsv(report, loc);
        PathSecurity.AtomicWriteAllText(outputFilePath, csv, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return outputFilePath;
    }

    public string BuildCsv(FullDeviceReport report, ILocalizer loc)
    {
        string sep = loc.LanguageCode.Equals("tr-TR", StringComparison.OrdinalIgnoreCase) ? ";" : ",";
        var sb = new StringBuilder(4096);

        // Standard 27 columns preserved as the primary row for seamless Excel asset-table aggregation
        var headers = new List<string>();
        var values = new List<string>();

        foreach (KeyValuePair<string, string> field in report.Core.StandardFields)
        {
            headers.Add(SafeTextEncoder.CsvEscape(field.Key));
            values.Add(SafeTextEncoder.CsvEscape(field.Value));
        }

        // Always emit System UUID column for consistent multi-device CSV column alignment
        headers.Add(SafeTextEncoder.CsvEscape(loc.Get("field.systemUuid")));
        values.Add(SafeTextEncoder.CsvEscape(string.IsNullOrWhiteSpace(report.Core.SystemUuid) ? loc.Get("common.unverified") : report.Core.SystemUuid));

        if (report.Mode == ReportMode.Advanced && report.Health is not null)
        {
            bool insufficient = !report.Health.HasMeasuredScore ||
                report.Health.StatusCategoryKey.Equals("insufficient", StringComparison.OrdinalIgnoreCase);
            string scoreVal = insufficient
                ? (string.IsNullOrWhiteSpace(report.Health.StatusCategoryLabel) ? loc.Get("health.status.insufficient") : report.Health.StatusCategoryLabel)
                : $"{report.Health.OverallScore} ({report.Health.ScoreBandLabel})";

            headers.Add(SafeTextEncoder.CsvEscape(loc.Get("health.overallScore")));
            values.Add(SafeTextEncoder.CsvEscape(scoreVal));

            headers.Add(SafeTextEncoder.CsvEscape(loc.Get("overview.criticalFindings")));
            values.Add(SafeTextEncoder.CsvEscape(report.Health.CriticalCount.ToString(CultureInfo.InvariantCulture)));

            headers.Add(SafeTextEncoder.CsvEscape(loc.Get("overview.highFindings")));
            values.Add(SafeTextEncoder.CsvEscape(report.Health.HighCount.ToString(CultureInfo.InvariantCulture)));

            headers.Add(SafeTextEncoder.CsvEscape(loc.Get("nav.section.peripherals")));
            values.Add(SafeTextEncoder.CsvEscape((report.Peripherals?.TotalActiveCount ?? 0).ToString(CultureInfo.InvariantCulture)));
        }

        sb.AppendLine(string.Join(sep, headers));
        sb.AppendLine(string.Join(sep, values));

        // Optional Corporate Handover section (technician, physical condition, asset tag, assignee, notes).
        // Emitted as a separate key/value block so the primary asset row keeps its column layout across devices.
        List<(string Key, string Value)> handoverRows = HtmlReportGenerator.BuildHandoverRows(report.Handover, loc);
        if (handoverRows.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(string.Join(sep, [SafeTextEncoder.CsvEscape(loc.Get("handover.label")), SafeTextEncoder.CsvEscape(loc.Get("health.value"))]));
            foreach ((string key, string value) in handoverRows)
            {
                sb.AppendLine(string.Join(sep, [SafeTextEncoder.CsvEscape(key), SafeTextEncoder.CsvEscape(value)]));
            }
        }

        // In Advanced mode, append structured Peripherals rows with DataReliability
        if (report.Mode == ReportMode.Advanced && report.Peripherals is not null && report.Peripherals.TotalActiveCount > 0)
        {
            sb.AppendLine();
            sb.AppendLine(string.Join(sep, [
                SafeTextEncoder.CsvEscape(loc.Get("periph.col.category")),
                SafeTextEncoder.CsvEscape(loc.Get("periph.col.manufacturer")),
                SafeTextEncoder.CsvEscape(loc.Get("periph.col.model")),
                SafeTextEncoder.CsvEscape(loc.Get("periph.col.serial")),
                SafeTextEncoder.CsvEscape(loc.Get("periph.col.connection")),
                SafeTextEncoder.CsvEscape(loc.Get("periph.col.details")),
                SafeTextEncoder.CsvEscape(loc.Get("reliability.label"))
            ]));

            foreach (MonitorDetail m in report.Peripherals.Monitors)
            {
                string typeLabel = m.IsInternal ? loc.Get("common.internal") : loc.Get("common.external");
                sb.AppendLine(string.Join(sep, [
                    SafeTextEncoder.CsvEscape($"{loc.Get("field.monitors")} ({typeLabel})"),
                    SafeTextEncoder.CsvEscape(m.Manufacturer),
                    SafeTextEncoder.CsvEscape(m.Model),
                    SafeTextEncoder.CsvEscape(m.SerialNumber),
                    SafeTextEncoder.CsvEscape(m.ConnectionType),
                    SafeTextEncoder.CsvEscape($"{m.ScreenSizeInches} | {m.Resolution} @ {m.RefreshRateHz}"),
                    SafeTextEncoder.CsvEscape(HtmlReportGenerator.LocalizeReliability(m.Reliability, loc))
                ]));
            }

            List<PeripheralDevice> activePeriphs =
            [
                .. report.Peripherals.PowerAndDocks,
                .. report.Peripherals.Keyboards,
                .. report.Peripherals.Mice,
                .. report.Peripherals.OtherPeripherals
            ];

            foreach (PeripheralDevice d in activePeriphs)
            {
                sb.AppendLine(string.Join(sep, [
                    SafeTextEncoder.CsvEscape(d.Category),
                    SafeTextEncoder.CsvEscape(d.Manufacturer),
                    SafeTextEncoder.CsvEscape(d.Model),
                    SafeTextEncoder.CsvEscape(d.SerialNumber),
                    SafeTextEncoder.CsvEscape(d.ConnectionType),
                    SafeTextEncoder.CsvEscape(string.IsNullOrWhiteSpace(d.Details) ? d.Status : d.Details),
                    SafeTextEncoder.CsvEscape(HtmlReportGenerator.LocalizeReliability(d.Reliability, loc))
                ]));
            }
        }

        // In Advanced mode, append structured Findings rows with localized severity labels
        if (report.Mode == ReportMode.Advanced && report.Health is not null && report.Health.Findings.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(string.Join(sep, [
                SafeTextEncoder.CsvEscape(loc.Get("finding.col.severity")),
                SafeTextEncoder.CsvEscape(loc.Get("finding.col.component")),
                SafeTextEncoder.CsvEscape(loc.Get("finding.col.title")),
                SafeTextEncoder.CsvEscape(loc.Get("finding.col.current")),
                SafeTextEncoder.CsvEscape(loc.Get("finding.col.expected")),
                SafeTextEncoder.CsvEscape(loc.Get("finding.col.recommendation"))
            ]));

            foreach (HealthFinding f in report.Health.Findings)
            {
                (_, string sevLabel) = HtmlReportGenerator.MapSeverity(f.Severity, loc);
                sb.AppendLine(string.Join(sep, [
                    SafeTextEncoder.CsvEscape(sevLabel),
                    SafeTextEncoder.CsvEscape(f.Component),
                    SafeTextEncoder.CsvEscape(f.Title),
                    SafeTextEncoder.CsvEscape(f.CurrentValue),
                    SafeTextEncoder.CsvEscape(f.ExpectedValue),
                    SafeTextEncoder.CsvEscape(f.Recommendation)
                ]));
            }
        }

        // v0.9.4: Structured Network Adapters section (appended below Row 1 so the primary asset row stays backward compatible)
        if (report.Core.NetworkAdapters.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(string.Join(sep, [
                SafeTextEncoder.CsvEscape(loc.Get("net.col.adapter")),
                SafeTextEncoder.CsvEscape(loc.Get("net.col.description")),
                SafeTextEncoder.CsvEscape(loc.Get("net.col.category")),
                SafeTextEncoder.CsvEscape(loc.Get("net.col.media")),
                SafeTextEncoder.CsvEscape(loc.Get("net.col.status")),
                SafeTextEncoder.CsvEscape("IPv4"),
                SafeTextEncoder.CsvEscape("IPv6"),
                SafeTextEncoder.CsvEscape(loc.Get("net.col.subnet")),
                SafeTextEncoder.CsvEscape(loc.Get("net.col.mac")),
                SafeTextEncoder.CsvEscape(loc.Get("net.col.gateway")),
                SafeTextEncoder.CsvEscape(loc.Get("net.col.dns")),
                SafeTextEncoder.CsvEscape(loc.Get("net.col.dhcp")),
                SafeTextEncoder.CsvEscape(loc.Get("net.col.linkSpeed")),
                SafeTextEncoder.CsvEscape("VLAN")
            ]));

            foreach (NetworkAdapterInfo n in report.Core.NetworkAdapters)
            {
                sb.AppendLine(string.Join(sep, [
                    SafeTextEncoder.CsvEscape(n.Name),
                    SafeTextEncoder.CsvEscape(n.Description),
                    SafeTextEncoder.CsvEscape(n.AdapterCategory),
                    SafeTextEncoder.CsvEscape(n.MediaKind),
                    SafeTextEncoder.CsvEscape(n.IsUp ? loc.Get("common.connected") : loc.Get("common.disconnected")),
                    SafeTextEncoder.CsvEscape(n.Ipv4Addresses),
                    SafeTextEncoder.CsvEscape(n.Ipv6Addresses),
                    SafeTextEncoder.CsvEscape(n.SubnetMasks),
                    SafeTextEncoder.CsvEscape(n.MacAddress),
                    SafeTextEncoder.CsvEscape(n.DefaultGateway),
                    SafeTextEncoder.CsvEscape(n.DnsServers),
                    SafeTextEncoder.CsvEscape(n.DhcpEnabled ? loc.Get("common.yes") : loc.Get("common.no")),
                    SafeTextEncoder.CsvEscape(n.LinkSpeed),
                    SafeTextEncoder.CsvEscape(n.VlanId)
                ]));
            }
        }

        // Optional Installed Software section when collected
        if (report.Core.InstalledSoftware.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(string.Join(sep, [
                SafeTextEncoder.CsvEscape(loc.Get("software.col.name")),
                SafeTextEncoder.CsvEscape(loc.Get("software.col.category")),
                SafeTextEncoder.CsvEscape(loc.Get("software.col.version")),
                SafeTextEncoder.CsvEscape(loc.Get("software.col.publisher")),
                SafeTextEncoder.CsvEscape(loc.Get("software.col.installDate")),
                SafeTextEncoder.CsvEscape(loc.Get("software.col.arch")),
                SafeTextEncoder.CsvEscape(loc.Get("software.col.scope"))
            ]));

            foreach (InstalledSoftwareInfo app in report.Core.InstalledSoftware)
            {
                string cat = Core.Services.SoftwareCategorizer.DisplayCategory(Core.Services.SoftwareCategorizer.ResolveCategory(app), loc);
                string scopeVal = !string.IsNullOrWhiteSpace(app.InstallSource) ? app.InstallSource : app.Scope;
                sb.AppendLine(string.Join(sep, [
                    SafeTextEncoder.CsvEscape(app.Name),
                    SafeTextEncoder.CsvEscape(cat),
                    SafeTextEncoder.CsvEscape(app.Version),
                    SafeTextEncoder.CsvEscape(app.Publisher),
                    SafeTextEncoder.CsvEscape(app.InstallDate),
                    SafeTextEncoder.CsvEscape(Core.Services.SoftwareCategorizer.NormalizeArchitecture(app.Architecture)),
                    SafeTextEncoder.CsvEscape(scopeVal)
                ]));
            }
        }
        else
        {
            sb.AppendLine();
            sb.AppendLine(string.Join(sep, [
                SafeTextEncoder.CsvEscape(loc.Get("nav.section.software")),
                SafeTextEncoder.CsvEscape(loc.Get(report.HasSoftwareInventory ? "software.empty" : "software.notIncluded"))
            ]));
        }

        return sb.ToString();
    }
}
