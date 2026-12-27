using System.Globalization;
using System.IO.Compression;
using System.Text;
using ITDeviceReporting.Core.Interfaces;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.Reporting;

/// <summary>
/// Pure OpenXML (.docx) generator using System.IO.Compression with zero third-party dependencies.
/// </summary>
public sealed class DocxReportGenerator : IReportGenerator
{
    public string Extension => ".docx";

    public string Generate(FullDeviceReport report, ILocalizer loc, string outputFilePath)
    {
        using IDisposable culture = ReportCulture.Use(loc);
        string documentXml = BuildDocumentXml(report, loc);
        string headerXml = BuildHeaderXml(report, loc);
        string footerXml = BuildFooterXml(loc);

        string dir = Path.GetDirectoryName(outputFilePath) ?? throw new ArgumentException("Invalid output path.", nameof(outputFilePath));
        string tempPath = Path.Combine(dir, $".{Path.GetFileName(outputFilePath)}.{Guid.NewGuid():N}.tmp");

        try
        {
            using (var archive = ZipFile.Open(tempPath, ZipArchiveMode.Create))
            {
                WriteEntry(archive, "[Content_Types].xml", ContentTypesXml);
                WriteEntry(archive, "_rels/.rels", RootRelsXml);
                WriteEntry(archive, "word/_rels/document.xml.rels", DocumentRelsXml);
                WriteEntry(archive, "word/header1.xml", headerXml);
                WriteEntry(archive, "word/footer1.xml", footerXml);
                WriteEntry(archive, "word/document.xml", documentXml);
            }

            File.Move(tempPath, outputFilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { /* Best-effort cleanup */ }
            }
        }

        return outputFilePath;
    }

    private static string BuildDocumentXml(FullDeviceReport report, ILocalizer loc)
    {
        bool adv = report.Mode == ReportMode.Advanced;
        string title = adv ? loc.Get("report.advancedTitle") : loc.Get("report.standardTitle");
        var body = new StringBuilder(16384);

        // Title Banner
        body.AppendLine(MakeHeading(title, "28", "0F2942"));
        body.AppendLine(MakeParagraph($"{loc.Get("app.fullTitle")} v{report.AppVersion} | {report.ComputerName} | {report.GeneratedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}", "475569", 18));
        body.AppendLine(MakeParagraph(loc.Get("common.readOnlyNotice"), "1D4ED8", 18));

        // 0. Optional Corporate Handover (technician, physical condition, asset tag, assignee, notes)
        List<(string Key, string Value)> handoverRows = HtmlReportGenerator.BuildHandoverRows(report.Handover, loc);
        if (handoverRows.Count > 0)
        {
            body.AppendLine(MakeHeading(loc.Get("handover.label"), "22", "1E3A5F"));
            body.AppendLine(MakeTable([loc.Get("health.metric"), loc.Get("health.value")],
                handoverRows.Select(r => new[] { r.Key, r.Value }).ToList()));
        }

        // 1. Standard Inventory Groups (plus System UUID & Platform in Device group)
        var fieldLookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> kv in report.Core.StandardFields)
        {
            fieldLookup[kv.Key] = kv.Value;
        }
        foreach (KeyValuePair<string, List<string>> group in report.Core.FieldGroups)
        {
            body.AppendLine(MakeHeading(group.Key, "22", "1E3A5F"));
            var rows = new List<string[]>();
            foreach (string key in group.Value)
            {
                string val = fieldLookup.TryGetValue(key, out string? v) ? v : loc.Get("common.unavailable");
                rows.Add([key, val]);
            }

            if (group.Key.Equals(loc.Get("group.device"), StringComparison.OrdinalIgnoreCase))
            {
                if (report.Core.SerialVerification is { } sv)
                {
                    string svText = HtmlReportGenerator.FormatSerialStatusBadge(sv.Status, loc);
                    if (!string.IsNullOrWhiteSpace(sv.PrimarySource)) svText += $" · {sv.PrimarySource}";
                    if (sv.Sources.Count > 0) svText += $" ({sv.Sources.Count} {loc.Get("serial.sourcesChecked")})";
                    rows.Add([loc.Get("serial.verificationLabel"), svText]);
                    if (sv.Status == SerialVerificationStatus.Conflicting && !string.IsNullOrWhiteSpace(sv.ConflictSummary))
                    {
                        rows.Add([loc.Get("serial.conflictDetail"), sv.ConflictSummary]);
                    }
                }
                if (!string.IsNullOrWhiteSpace(report.Core.SystemUuid))
                {
                    rows.Add([loc.Get("field.systemUuid"), report.Core.SystemUuid]);
                }

                if (!string.IsNullOrWhiteSpace(report.Core.HardwareBuildType))
                {
                    rows.Add([loc.Get("field.hardwareBuildType"), report.Core.HardwareBuildType]);
                }
            }

            body.AppendLine(MakeTable([loc.Get("health.metric"), loc.Get("health.value")], rows));
        }

        // Physical Disks & SMART Telemetry
        if (report.Core.PhysicalDisks.Count > 0)
        {
            body.AppendLine(MakeHeading(loc.Get("hw.disksTitle"), "20", "1E3A5F"));
            var dRows = new List<string[]>();
            for (int i = 0; i < report.Core.PhysicalDisks.Count; i++)
            {
                PhysicalDiskInfo d = report.Core.PhysicalDisks[i];
                DiskHealthTelemetry? dt = (report.Telemetry is not null && i < report.Telemetry.DiskHealth.Count ? report.Telemetry.DiskHealth[i] : null)
                    ?? report.Telemetry?.DiskHealth.FirstOrDefault(x => x.Model.Equals(d.Model, StringComparison.OrdinalIgnoreCase));
                string smart = dt is not null && !string.IsNullOrWhiteSpace(dt.SmartStatusText)
                    ? dt.SmartStatusText
                    : loc.Get("common.smartUnavailable");
                dRows.Add([d.Model, $"{d.SizeGb:0.#} GB ({d.MediaType}/{d.BusType})", d.SerialNumber, smart]);
            }
            body.AppendLine(MakeTable([loc.Get("hw.col.model"), loc.Get("hw.col.capacity"), loc.Get("hw.col.serial"), loc.Get("hw.col.smartStatus")], dRows));
        }

        // Network Adapters (Physical / Virtual / VPN, Ethernet / Wi-Fi, IPv4 / IPv6, DHCP, link speed, VLAN)
        body.AppendLine(MakeHeading($"{loc.Get("nav.section.network")} ({report.Core.NetworkAdapters.Count})", "20", "1E3A5F"));
        if (report.Core.NetworkAdapters.Count == 0)
        {
            body.AppendLine(MakeParagraph(loc.Get("common.unavailable"), "475569", 18));
        }
        else
        {
            var nRows = report.Core.NetworkAdapters.Select(n =>
            {
                string label = !string.IsNullOrWhiteSpace(n.Name) && !n.Name.Equals(n.Description, StringComparison.OrdinalIgnoreCase)
                    ? $"{n.Name} ({n.Description})"
                    : n.Description;
                string typeStatus = $"{(n.IsUp ? loc.Get("common.connected") : loc.Get("common.disconnected"))} · {n.AdapterCategory}/{(string.IsNullOrWhiteSpace(n.MediaKind) ? "—" : n.MediaKind)}";
                if (!string.IsNullOrWhiteSpace(n.VlanId)) typeStatus += $" · VLAN {n.VlanId}";
                string ip = string.Join(" | ", new[]
                {
                    string.IsNullOrWhiteSpace(n.SubnetMasks) ? n.Ipv4Addresses : $"{n.Ipv4Addresses} ({n.SubnetMasks})",
                    n.Ipv6Addresses
                }.Where(x => !string.IsNullOrWhiteSpace(x)));
                return new[]
                {
                    Dash(label),
                    typeStatus,
                    Dash(string.IsNullOrWhiteSpace(ip) ? n.IpAddresses : ip),
                    Dash(n.MacAddress),
                    $"{Dash(n.DefaultGateway)} / {Dash(n.DnsServers)}",
                    $"{Dash(n.LinkSpeed)} · DHCP: {(n.DhcpEnabled ? loc.Get("common.yes") : loc.Get("common.no"))}"
                };
            }).ToList();
            body.AppendLine(MakeTable([
                loc.Get("net.col.adapter"), loc.Get("net.col.typeStatus"), loc.Get("net.col.ip"),
                loc.Get("net.col.mac"), $"{loc.Get("net.col.gateway")} / {loc.Get("net.col.dns")}", loc.Get("net.col.linkSpeed")], nRows));
        }

        if (adv)
        {
            // 2. Peripherals (with DataReliability)
            PeripheralInventoryData p = report.Peripherals ?? new PeripheralInventoryData();
            body.AppendLine(MakeHeading(loc.Get("nav.section.peripherals"), "22", "1E3A5F"));
            if (p.Monitors.Count > 0)
            {
                var mRows = p.Monitors.Select(m => new[]
                {
                    m.IsInternal ? loc.Get("common.internal") : loc.Get("common.external"),
                    $"{m.Manufacturer} {m.Model}".Trim(),
                    m.SerialNumber,
                    $"{m.Resolution} @ {m.RefreshRateHz} ({m.ConnectionType})",
                    HtmlReportGenerator.LocalizeReliability(m.Reliability, loc)
                }).ToList();
                body.AppendLine(MakeTable([
                    loc.Get("periph.col.screenType"), loc.Get("periph.col.model"), loc.Get("periph.col.serial"),
                    loc.Get("periph.col.details"), loc.Get("reliability.label")], mRows));
            }

            List<PeripheralDevice> allActive = [.. p.PowerAndDocks, .. p.Keyboards, .. p.Mice, .. p.OtherPeripherals];
            if (allActive.Count > 0)
            {
                var pRows = allActive.Select(d => new[]
                {
                    d.Category,
                    d.Manufacturer,
                    d.Model,
                    d.SerialNumber,
                    d.ConnectionType,
                    HtmlReportGenerator.LocalizeReliability(d.Reliability, loc)
                }).ToList();
                body.AppendLine(MakeTable([
                    loc.Get("periph.col.category"), loc.Get("periph.col.manufacturer"), loc.Get("periph.col.model"),
                    loc.Get("periph.col.serial"), loc.Get("periph.col.connection"), loc.Get("reliability.label")], pRows));
            }

            // 3. Security Controls with Reliability
            SecuritySummary s = report.Core.Security;
            HealthTelemetryData? t = report.Telemetry;
            body.AppendLine(MakeHeading(loc.Get("nav.section.security"), "22", "1E3A5F"));
            var secRows = new List<string[]>
            {
                new[] { loc.Get("field.secureBoot"), s.SecureBootText, HtmlReportGenerator.LocalizeReliability(s.SecureBootReliability, loc) },
                new[] { loc.Get("field.tpm"), s.TpmText, HtmlReportGenerator.LocalizeReliability(s.TpmReliability, loc) },
                new[] { loc.Get("field.bitlocker"), s.BitLockerText, HtmlReportGenerator.LocalizeReliability(s.BitLockerReliability, loc) },
                new[] { loc.Get("field.antivirus"), s.AntivirusText, HtmlReportGenerator.LocalizeReliability(s.AntivirusReliability, loc) },
                new[] { loc.Get("field.joinStatus"), s.JoinStatusText, HtmlReportGenerator.LocalizeReliability(s.JoinStatusReliability, loc) },
                new[] { loc.Get("field.license"), s.LicenseText, HtmlReportGenerator.LocalizeReliability(s.LicenseReliability, loc) }
            };
            if (t is not null)
            {
                secRows.Add([loc.Get("security.defender"), t.DefenderStatusText, HtmlReportGenerator.LocalizeReliability(t.DefenderReliability, loc)]);
                secRows.Add([loc.Get("security.firewall"), t.FirewallSummaryText, HtmlReportGenerator.LocalizeReliability(t.FirewallReliability, loc)]);
                secRows.Add([loc.Get("security.uac"), t.UacEnabled.HasValue ? (t.UacEnabled.Value ? loc.Get("common.enabled") : loc.Get("common.disabled")) : loc.Get("common.unavailable"), HtmlReportGenerator.LocalizeReliability(t.UacReliability, loc)]);
                secRows.Add([loc.Get("security.windowsUpdate"), t.WindowsUpdateSummaryText, HtmlReportGenerator.LocalizeReliability(t.WindowsUpdateReliability, loc)]);
            }
            body.AppendLine(MakeTable([loc.Get("security.control"), loc.Get("security.state"), loc.Get("reliability.label")], secRows));

            // 4. Health Score
            if (report.Health is not null)
            {
                bool insufficient = !report.Health.HasMeasuredScore ||
                    report.Health.StatusCategoryKey.Equals("insufficient", StringComparison.OrdinalIgnoreCase);
                string scoreHeading = insufficient
                    ? $"{loc.Get("health.overallScore")}: — ({report.Health.StatusCategoryLabel})"
                    : $"{loc.Get("health.overallScore")}: {report.Health.OverallScore} / 100 ({report.Health.ScoreBandLabel})";
                body.AppendLine(MakeHeading(scoreHeading, "22", "1E3A5F"));
                var catRows = report.Health.Categories.Select(c => new[] { c.DisplayName, c.Weight.ToString(CultureInfo.InvariantCulture), c.Summary }).ToList();
                body.AppendLine(MakeTable([loc.Get("health.categoryScores"), loc.Get("health.weight"), loc.Get("health.score")], catRows));

                // 5. Findings & Recommendations (localized severity!)
                body.AppendLine(MakeHeading(loc.Get("nav.section.findings"), "22", "1E3A5F"));
                if (report.Health.Findings.Count == 0)
                {
                    body.AppendLine(MakeParagraph(loc.Get("finding.empty"), "475569", 20));
                }
                else
                {
                    var fRows = report.Health.Findings.Select(f =>
                    {
                        (_, string sevLabel) = HtmlReportGenerator.MapSeverity(f.Severity, loc);
                        return new[]
                        {
                            sevLabel,
                            f.Title,
                            f.CurrentValue,
                            f.Recommendation
                        };
                    }).ToList();
                    body.AppendLine(MakeTable([
                        loc.Get("finding.col.severity"), loc.Get("finding.col.title"),
                        loc.Get("finding.col.current"), loc.Get("finding.col.recommendation")], fRows));
                }
            }
        }

        // Optional Installed Software table when collected
        if (report.Core.InstalledSoftware.Count > 0)
        {
            body.AppendLine(MakeHeading($"{loc.Get("nav.section.software")} ({report.Core.InstalledSoftware.Count})", "22", "1E3A5F"));
            SoftwareInventorySummary swSummary = Core.Services.SoftwareCategorizer.BuildSummary(report.Core.InstalledSoftware);
            var swSummaryRows = new List<string[]>
            {
                new[] { loc.Get("software.summary.total"), swSummary.TotalCount.ToString(CultureInfo.InvariantCulture) },
                new[] { "64-bit / 32-bit", $"{swSummary.Count64Bit} / {swSummary.Count32Bit}" + (swSummary.CountUnknownArch > 0 ? $" (+{swSummary.CountUnknownArch} {loc.Get("common.unknown")})" : string.Empty) },
                new[] { loc.Get("software.col.scope"), $"{loc.Get("software.filterSystem")}: {swSummary.SystemScopeCount} · {loc.Get("software.filterUser")}: {swSummary.UserScopeCount}" },
                new[] { loc.Get("software.summary.publishers"), swSummary.UniquePublisherCount.ToString(CultureInfo.InvariantCulture) },
                new[] { loc.Get("software.summary.categories"), string.Join(" · ", swSummary.CategoryCounts.Select(kv => $"{Core.Services.SoftwareCategorizer.DisplayCategory(kv.Key, loc)}: {kv.Value}")) },
                new[] { loc.Get("software.summary.topPublishers"), string.Join(" · ", Core.Services.SoftwareCategorizer.TopPublishers(report.Core.InstalledSoftware, 8).Select(p => $"{p.Publisher}: {p.Count}")) }
            };
            body.AppendLine(MakeTable([loc.Get("health.metric"), loc.Get("health.value")], swSummaryRows));

            var swRows = report.Core.InstalledSoftware.Select(a => new[]
            {
                a.Name,
                Core.Services.SoftwareCategorizer.DisplayCategory(Core.Services.SoftwareCategorizer.ResolveCategory(a), loc),
                string.IsNullOrWhiteSpace(a.Version) ? "—" : a.Version,
                string.IsNullOrWhiteSpace(a.Publisher) ? "—" : a.Publisher,
                string.IsNullOrWhiteSpace(a.InstallDate) ? "—" : a.InstallDate,
                string.IsNullOrWhiteSpace(a.Architecture) ? "—" : Core.Services.SoftwareCategorizer.NormalizeArchitecture(a.Architecture),
                Dash(!string.IsNullOrWhiteSpace(a.InstallSource) ? a.InstallSource : a.Scope)
            }).ToList();
            body.AppendLine(MakeTable([
                loc.Get("software.col.name"),
                loc.Get("software.col.category"),
                loc.Get("software.col.version"),
                loc.Get("software.col.publisher"),
                loc.Get("software.col.installDate"),
                loc.Get("software.col.arch"),
                loc.Get("software.col.scope")], swRows));
        }
        else
        {
            body.AppendLine(MakeHeading(loc.Get("nav.section.software"), "22", "1E3A5F"));
            body.AppendLine(MakeParagraph(loc.Get(report.HasSoftwareInventory ? "software.empty" : "software.notIncluded"), "475569", 18));
        }

        // Warnings
        if (report.Warnings.Count > 0)
        {
            body.AppendLine(MakeHeading(loc.Get("health.warningsTitle"), "22", "1E3A5F"));
            foreach (CollectionWarning w in report.Warnings)
            {
                body.AppendLine(MakeParagraph($"[{w.Category}] {w.FieldName}: {w.Reason}", "475569", 18));
            }
        }

        body.AppendLine(MakeParagraph(loc.Get("common.standardsDisclaimer"), "64748B", 16));

        return $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
              <w:body>
                {body}
                <w:sectPr>
                  <w:headerReference w:type="default" r:id="rId1"/>
                  <w:footerReference w:type="default" r:id="rId2"/>
                  <w:pgSz w:w="11906" w:h="16838"/>
                  <w:pgMar w:top="1080" w:right="1080" w:bottom="1080" w:left="1080"/>
                </w:sectPr>
              </w:body>
            </w:document>
            """;
    }

    private static string Dash(string? v) => string.IsNullOrWhiteSpace(v) ? "—" : v;

    private static string MakeHeading(string text, string sizeHalfPt, string colorHex)
    {
        string x = SafeTextEncoder.XmlEscape(text);
        return $"<w:p><w:pPr><w:spacing w:before=\"200\" w:after=\"80\"/></w:pPr><w:r><w:rPr><w:b/><w:color w:val=\"{colorHex}\"/><w:sz w:val=\"{sizeHalfPt}\"/></w:rPr><w:t xml:space=\"preserve\">{x}</w:t></w:r></w:p>";
    }

    private static string MakeParagraph(string text, string colorHex, int sizeHalfPt)
    {
        string x = SafeTextEncoder.XmlEscape(text);
        return $"<w:p><w:pPr><w:spacing w:after=\"80\"/></w:pPr><w:r><w:rPr><w:color w:val=\"{colorHex}\"/><w:sz w:val=\"{sizeHalfPt}\"/></w:rPr><w:t xml:space=\"preserve\">{x}</w:t></w:r></w:p>";
    }

    private static string MakeTable(string[] headers, List<string[]> rows)
    {
        var sb = new StringBuilder();
        sb.Append("<w:tbl><w:tblPr><w:tblW w:w=\"9746\" w:type=\"dxa\"/><w:tblBorders><w:top w:val=\"single\" w:sz=\"4\" w:color=\"CBD5E1\"/><w:left w:val=\"single\" w:sz=\"4\" w:color=\"CBD5E1\"/><w:bottom w:val=\"single\" w:sz=\"4\" w:color=\"CBD5E1\"/><w:right w:val=\"single\" w:sz=\"4\" w:color=\"CBD5E1\"/><w:insideH w:val=\"single\" w:sz=\"4\" w:color=\"E2E8F0\"/><w:insideV w:val=\"single\" w:sz=\"4\" w:color=\"E2E8F0\"/></w:tblBorders></w:tblPr><w:tblGrid>");
        int colW = headers.Length > 0 ? Math.Max(800, 9746 / headers.Length) : 9746;
        for (int c = 0; c < headers.Length; c++)
        {
            sb.Append($"<w:gridCol w:w=\"{colW}\"/>");
        }
        sb.AppendLine("</w:tblGrid>");

        // Header row
        sb.Append("<w:tr>");
        foreach (string h in headers)
        {
            sb.Append($"<w:tc><w:tcPr><w:shd w:val=\"clear\" w:fill=\"0F2942\"/></w:tcPr><w:p><w:r><w:rPr><w:b/><w:color w:val=\"FFFFFF\"/><w:sz w:val=\"18\"/></w:rPr><w:t xml:space=\"preserve\">{SafeTextEncoder.XmlEscape(h)}</w:t></w:r></w:p></w:tc>");
        }
        sb.AppendLine("</w:tr>");

        // Data rows
        for (int i = 0; i < rows.Count; i++)
        {
            string fill = i % 2 == 1 ? "F8FAFC" : "FFFFFF";
            sb.Append("<w:tr>");
            foreach (string cell in rows[i])
            {
                sb.Append($"<w:tc><w:tcPr><w:shd w:val=\"clear\" w:fill=\"{fill}\"/></w:tcPr><w:p><w:r><w:rPr><w:sz w:val=\"18\"/></w:rPr><w:t xml:space=\"preserve\">{SafeTextEncoder.XmlEscape(cell)}</w:t></w:r></w:p></w:tc>");
            }
            sb.AppendLine("</w:tr>");
        }

        sb.AppendLine("</w:tbl>");
        return sb.ToString();
    }

    private static string BuildHeaderXml(FullDeviceReport report, ILocalizer loc) => $"""
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <w:hdr xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
          <w:p><w:r><w:rPr><w:color w:val="64748B"/><w:sz w:val="16"/></w:rPr><w:t xml:space="preserve">{SafeTextEncoder.XmlEscape(loc.Get("app.fullTitle"))} — {SafeTextEncoder.XmlEscape(report.ComputerName)}</w:t></w:r></w:p>
        </w:hdr>
        """;

    private static string BuildFooterXml(ILocalizer loc) => $"""
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <w:ftr xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
          <w:p><w:r><w:rPr><w:color w:val="64748B"/><w:sz w:val="16"/></w:rPr><w:t xml:space="preserve">{SafeTextEncoder.XmlEscape(loc.Get("common.readOnlyNotice"))}</w:t></w:r></w:p>
        </w:ftr>
        """;

    private static void WriteEntry(ZipArchive archive, string entryPath, string content)
    {
        ZipArchiveEntry entry = archive.CreateEntry(entryPath, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    private const string ContentTypesXml = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
          <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
          <Default Extension="xml" ContentType="application/xml"/>
          <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
          <Override PartName="/word/header1.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.header+xml"/>
          <Override PartName="/word/footer1.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.footer+xml"/>
        </Types>
        """;

    private const string RootRelsXml = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
        </Relationships>
        """;

    private const string DocumentRelsXml = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/header" Target="header1.xml"/>
          <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/footer" Target="footer1.xml"/>
        </Relationships>
        """;
}
