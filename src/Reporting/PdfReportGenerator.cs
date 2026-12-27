using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using ITDeviceReporting.Core.Interfaces;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace ITDeviceReporting.Reporting;

/// <summary>
/// Generates print-ready A4 PDF reports natively in-process using PDFsharp (MIT License).
/// Completely independent of Microsoft Edge, Google Chrome, WebView2, or internet access:
/// works reliably on Windows 10, Windows 10 LTSC, GPO-locked endpoints, and Windows 11.
/// </summary>
public sealed partial class PdfReportGenerator : IReportGenerator
{
    internal static readonly XColor NavyColor = XColor.FromArgb(15, 41, 66);
    internal static readonly XColor NavyLightColor = XColor.FromArgb(22, 54, 84);
    internal static readonly XColor AccentColor = XColor.FromArgb(29, 78, 216);
    internal static readonly XColor SkyColor = XColor.FromArgb(56, 189, 248);
    internal static readonly XColor SurfaceAltColor = XColor.FromArgb(248, 250, 252);
    internal static readonly XColor ZebraColor = XColor.FromArgb(250, 251, 253);
    internal static readonly XColor BorderColor = XColor.FromArgb(203, 213, 225);
    internal static readonly XColor BorderSoftColor = XColor.FromArgb(226, 232, 240);
    internal static readonly XColor TextColor = XColor.FromArgb(15, 23, 42);
    internal static readonly XColor MutedColor = XColor.FromArgb(71, 85, 105);
    internal static readonly XColor InfoBannerBg = XColor.FromArgb(239, 246, 255);
    internal static readonly XColor InfoBannerBorder = XColor.FromArgb(191, 219, 254);
    internal static readonly XColor InfoBannerText = XColor.FromArgb(30, 58, 138);

    internal static readonly XColor OkBg = XColor.FromArgb(220, 252, 231);
    internal static readonly XColor OkFg = XColor.FromArgb(22, 101, 52);
    internal static readonly XColor WarnBg = XColor.FromArgb(254, 243, 199);
    internal static readonly XColor WarnFg = XColor.FromArgb(146, 64, 14);
    internal static readonly XColor HighBg = XColor.FromArgb(255, 237, 213);
    internal static readonly XColor HighFg = XColor.FromArgb(154, 52, 18);
    internal static readonly XColor ErrBg = XColor.FromArgb(254, 226, 226);
    internal static readonly XColor ErrFg = XColor.FromArgb(153, 27, 27);
    internal static readonly XColor InfoBg = XColor.FromArgb(219, 234, 254);
    internal static readonly XColor InfoFg = XColor.FromArgb(30, 64, 175);
    internal static readonly XColor NeutralBg = XColor.FromArgb(226, 232, 240);
    internal static readonly XColor NeutralFg = XColor.FromArgb(51, 65, 85);

    private static readonly Lazy<byte[]?> LogoPngBytes = new(LoadEmbeddedLogoBytes);

    public PdfReportGenerator(HtmlReportGenerator? _ = null)
    {
        PdfFontResolver.EnsureRegistered();
    }

    public string Extension => ".pdf";

    public string Generate(FullDeviceReport report, ILocalizer loc, string outputFilePath)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(loc);

        using IDisposable culture = ReportCulture.Use(loc);
        PdfFontResolver.EnsureRegistered();

        string fullOutPath = Path.GetFullPath(outputFilePath);
        string dir = Path.GetDirectoryName(fullOutPath)
            ?? throw new ArgumentException("Invalid PDF output path.", nameof(outputFilePath));
        if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

        string tempPdf = Path.Combine(dir, $".{Path.GetFileName(fullOutPath)}.{Guid.NewGuid():N}.tmp.pdf");

        try
        {
            using var doc = new PdfDocument();
            doc.Info.Title = ResolveDocumentTitle(report, loc);
            doc.Info.Author = "Mustafa Gültekin";
            doc.Info.Creator = $"SysLedger v{report.AppVersion}";
            doc.Info.Subject = $"{report.ComputerName} ({report.Mode})";
            doc.Info.CreationDate = report.GeneratedAt.LocalDateTime;

            if (report.Mode == ReportMode.OnePageSummary)
            {
                RenderOnePageSummary(doc, report, loc);
            }
            else
            {
                RenderMultiPageReport(doc, report, loc);
            }

            doc.Save(tempPdf);

            if (!IsValidPdfFile(tempPdf))
            {
                throw new InvalidOperationException("Generated PDF failed header integrity verification.");
            }

            File.Move(tempPdf, outputFilePath, overwrite: true);
            return outputFilePath;
        }
        finally
        {
            if (File.Exists(tempPdf))
            {
                try { File.Delete(tempPdf); } catch { /* Best effort cleanup */ }
            }
        }
    }

    private static void RenderMultiPageReport(PdfDocument doc, FullDeviceReport report, ILocalizer loc)
    {
        using var ctx = new PdfFlowContext(doc, report, loc);

        // Page 1 full corporate banner
        ctx.DrawCoverBanner();

        // Read-only notice bar
        ctx.DrawNoticeStrip(loc.Get("common.readOnlyNotice"));

        // Optional Corporate Handover Metadata
        List<(string Key, string Value)> handoverRows = HtmlReportGenerator.BuildHandoverRows(report.Handover, loc);
        if (handoverRows.Count > 0)
        {
            ctx.DrawSectionHeading(loc.Get("handover.label"));
            ctx.DrawKeyValueGrid(handoverRows);
        }

        // 1. Overview KPI Strip
        ctx.DrawSectionHeading(loc.Get("nav.section.overview"));
        CoreInventoryData c = report.Core;
        string modeLabel = report.Mode == ReportMode.Advanced ? loc.Get("mode.advanced.title") : loc.Get("mode.standard.title");
        string secPosture = ResolveSecurityPostureText(report, loc, out XColor secColor);

        var kpis = new List<(string Label, string Value, string Sub, XColor? Accent)>
        {
            (loc.Get("field.computerName"), OrDash(c.ComputerName), c.DeviceType, null),
            (loc.Get("field.manufacturerModel"), OrFallback(c.ManufacturerModel, loc.Get("common.unverified")),
                string.IsNullOrWhiteSpace(c.SerialNumber) ? loc.Get("common.unverified") : $"{loc.Get("field.serialNumber")}: {c.SerialNumber}", null),
            (loc.Get("field.activeUser"), OrDash(c.ActiveUser),
                report.IsAdministrator ? loc.Get("home.privilegeAdmin") : loc.Get("home.privilegeStandard"), null),
            (loc.Get("report.generatedAt"), report.GeneratedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), modeLabel, null),
            (loc.Get("field.cpu"), OrDash(c.CpuName), $"{c.CpuCores}C / {c.CpuLogicalProcessors}T", null),
            (loc.Get("field.ramTotal"), OrDash(c.RamTotalSummary),
                c.FreeRamGb.HasValue ? $"{c.FreeRamGb:0.#} GB {(loc.LanguageCode == "tr-TR" ? "boş" : "free")}" : string.Empty, null),
            (loc.Get("field.systemDrive"), OrDash(c.SystemDriveSummary), OrDash(c.StorageSummary), null),
            (loc.Get("overview.securityStatus"), secPosture, OrDash(c.Security.JoinStatusText), secColor)
        };
        ctx.DrawKpiCards(kpis, columns: 4);

        // 2. Health Summary (Advanced mode)
        if (report.Health is not null)
        {
            RenderHealthSection(ctx, report.Health, loc);
        }

        // 3. Device & Identity
        ctx.DrawSectionHeading(loc.Get("nav.section.device"));
        string serialVal = string.IsNullOrWhiteSpace(c.SerialNumber)
            ? HtmlReportGenerator.FormatSerialStatusFallback(c.SerialVerification, loc)
            : (c.SerialVerification is { Sources.Count: > 0 } sv && !string.IsNullOrWhiteSpace(sv.PrimarySource)
                ? $"{c.SerialNumber} [{HtmlReportGenerator.FormatSerialStatusBadge(sv.Status, loc)} · {sv.PrimarySource}]"
                : c.SerialNumber);

        var deviceRows = new List<(string K, string V)>
        {
            (loc.Get("field.deviceType"), OrDash(c.DeviceType)),
            (loc.Get("field.hardwareBuildType"), OrFallback(c.HardwareBuildType, loc.Get("common.unknown"))),
            (loc.Get("field.computerName"), OrDash(c.ComputerName)),
            (loc.Get("field.activeUser"), OrDash(c.ActiveUser)),
            (loc.Get("field.manufacturerModel"), OrFallback(c.ManufacturerModel, loc.Get("common.unverified"))),
            (loc.Get("field.serialNumber"), serialVal),
            (loc.Get("field.systemUuid"), OrFallback(c.SystemUuid, loc.Get("common.unverified"))),
            (loc.Get("field.motherboard"), OrFallback(c.Motherboard, loc.Get("common.unverified"))),
            (loc.Get("field.bios"), OrFallback(c.BiosSummary, loc.Get("common.unavailable")))
        };
        if (c.SerialVerification is { Status: SerialVerificationStatus.Conflicting } svC && !string.IsNullOrWhiteSpace(svC.ConflictSummary))
        {
            deviceRows.Add((loc.Get("serial.conflictDetail"), svC.ConflictSummary));
        }
        ctx.DrawKeyValueGrid(deviceRows);

        // 4. Hardware
        ctx.DrawSectionHeading(loc.Get("nav.section.hardware"));
        ctx.DrawKeyValueGrid(
        [
            (loc.Get("field.cpu"), OrDash(c.CpuSummary)),
            (loc.Get("field.ramTotal"), OrDash(c.RamTotalSummary)),
            (loc.Get("field.ramModules"), OrDash(c.RamModulesSummary)),
            (loc.Get("field.gpu"), OrDash(c.GpuSummary)),
            (loc.Get("field.monitors"), OrDash(c.MonitorsSummary)),
            (loc.Get("field.resolution"), OrDash(c.ResolutionSummary)),
            (loc.Get("field.battery"), OrDash(c.BatterySummary))
        ]);

        // RAM Modules Table
        if (c.RamModules.Count > 0)
        {
            ctx.DrawSubHeading(loc.Get("field.ramModules"));
            var rows = c.RamModules.Select(m => new[]
            {
                OrDash(m.Slot),
                $"{m.CapacityGb:0.#} GB",
                OrDash(m.MemoryType),
                m.ConfiguredSpeedMhz > 0 ? $"{m.ConfiguredSpeedMhz} MHz" : (m.SpeedMhz > 0 ? $"{m.SpeedMhz} MHz" : "—"),
                OrDash(m.Manufacturer),
                OrDash(m.PartNumber)
            }).ToList();
            ctx.DrawTable(
                ["Slot", loc.Get("hw.col.capacity"), loc.Get("hw.col.type"), "MHz", loc.Get("hw.col.manufacturer"), "Part No"],
                [0.14, 0.12, 0.12, 0.14, 0.22, 0.26],
                rows);
        }

        // Physical Disks Table
        if (c.PhysicalDisks.Count > 0)
        {
            ctx.DrawSubHeading(loc.Get("hw.disksTitle"));
            bool showSmart = report.Telemetry is not null;
            List<string> headers = [loc.Get("hw.col.model"), loc.Get("hw.col.type"), loc.Get("hw.col.capacity"), loc.Get("hw.col.serial"), loc.Get("hw.col.storageHealth")];
            List<double> widths = showSmart ? [0.30, 0.12, 0.11, 0.19, 0.12, 0.16] : [0.34, 0.14, 0.12, 0.24, 0.16];
            if (showSmart) headers.Add(loc.Get("hw.col.smartStatus"));

            var rows = new List<string[]>();
            for (int i = 0; i < c.PhysicalDisks.Count; i++)
            {
                PhysicalDiskInfo d = c.PhysicalDisks[i];
                string modelTxt = d.IsSystemDisk ? $"{d.Model} [C:]" : d.Model;
                string typeTxt = $"{d.MediaType} / {d.BusType}".Trim(' ', '/');
                if (showSmart)
                {
                    DiskHealthTelemetry? dt = i < report.Telemetry!.DiskHealth.Count ? report.Telemetry.DiskHealth[i] : null;
                    string smartTxt = dt is not null ? dt.SmartStatusText : loc.Get("common.unavailable");
                    if (dt?.TemperatureC.HasValue == true) smartTxt += $" ({dt.TemperatureC} °C)";
                    rows.Add([modelTxt, OrDash(typeTxt), $"{d.SizeGb:0.#} GB", OrFallback(d.SerialNumber, "—"), LocalizeDiskHealth(d.HealthStatus, loc), smartTxt]);
                }
                else
                {
                    rows.Add([modelTxt, OrDash(typeTxt), $"{d.SizeGb:0.#} GB", OrFallback(d.SerialNumber, "—"), LocalizeDiskHealth(d.HealthStatus, loc)]);
                }
            }
            ctx.DrawTable(headers.ToArray(), widths.ToArray(), rows);
        }

        // Logical Volumes Table
        if (c.LogicalDisks.Count > 0)
        {
            ctx.DrawSubHeading(loc.Get("hw.volumesTitle"));
            var rows = c.LogicalDisks.Select(v => new[]
            {
                v.DriveLetter,
                OrDash(v.VolumeName),
                OrDash(v.FileSystem),
                $"{v.TotalGb:0.#} GB",
                $"{v.FreeGb:0.#} GB ({v.FreePercent:0.#}%)"
            }).ToList();
            ctx.DrawTable(
                [loc.Get("hw.col.drive"), loc.Get("hw.col.label"), loc.Get("hw.col.fileSystem"), loc.Get("hw.col.capacity"), loc.Get("hw.col.freeSpace")],
                [0.12, 0.28, 0.16, 0.18, 0.26],
                rows);
        }

        // 5. OS & Security
        ctx.DrawSectionHeading($"{loc.Get("nav.section.os")} & {loc.Get("nav.section.security")}");
        var osRows = new List<(string K, string V)>
        {
            (loc.Get("field.os"), OrDash(c.OsSummary)),
            (loc.Get("field.osInstallDate"), OrDash(c.OsInstallDate)),
            (loc.Get("field.lastBoot"), OrDash(c.LastBootText)),
            (loc.Get("field.uptime"), OrDash(c.UptimeText)),
            (loc.Get("field.joinStatus"), OrDash(c.Security.JoinStatusText)),
            (loc.Get("field.secureBoot"), OrDash(c.Security.SecureBootText)),
            (loc.Get("field.tpm"), OrDash(c.Security.TpmText)),
            (loc.Get("field.bitlocker"), OrDash(c.Security.BitLockerText)),
            (loc.Get("field.antivirus"), OrDash(c.Security.AntivirusText)),
            (loc.Get("field.license"), OrDash(c.Security.LicenseText))
        };

        if (report.Telemetry is not null)
        {
            HealthTelemetryData t = report.Telemetry;
            osRows.Add((loc.Get("security.firewall"), OrDash(t.FirewallSummaryText)));
            osRows.Add((loc.Get("security.uac"), t.UacEnabled.HasValue ? (t.UacEnabled.Value ? loc.Get("common.enabled") : loc.Get("common.disabled")) : loc.Get("common.unavailable")));
            osRows.Add((loc.Get("health.pendingReboot"), t.PendingReboot ? $"{loc.Get("common.yes")} ({string.Join(", ", t.PendingRebootReasons)})" : loc.Get("common.no")));
            osRows.Add((loc.Get("security.windowsUpdate"), OrDash(t.WindowsUpdateSummaryText)));
        }
        ctx.DrawKeyValueGrid(osRows);

        // 6. 30-Day System Diagnostics, BSOD/Minidump & Windows Update (Advanced mode)
        if (report.Telemetry is not null)
        {
            RenderDiagnosticsSection(ctx, report, loc);
        }

        // 7. Network
        ctx.DrawSectionHeading(loc.Get("nav.section.network"));
        if (c.NetworkAdapters.Count == 0)
        {
            ctx.DrawParagraph(loc.Get("common.disconnected"), MutedColor);
        }
        else
        {
            var netRows = c.NetworkAdapters.Select(n =>
            {
                string adapterLabel = !string.IsNullOrWhiteSpace(n.Name) && !n.Name.Equals(n.Description, StringComparison.OrdinalIgnoreCase)
                    ? $"{n.Name} ({n.Description})"
                    : n.Description;
                string typeStatus = $"{(n.IsUp ? loc.Get("common.connected") : loc.Get("common.disconnected"))} · {n.AdapterCategory}/{OrDash(n.MediaKind)}";
                if (!string.IsNullOrWhiteSpace(n.VlanId)) typeStatus += $" · VLAN {n.VlanId}";
                string ipText = !string.IsNullOrWhiteSpace(n.Ipv4Addresses)
                    ? (string.IsNullOrWhiteSpace(n.SubnetMasks) ? n.Ipv4Addresses : $"{n.Ipv4Addresses} ({n.SubnetMasks})")
                    : OrDash(n.IpAddresses);
                return new[]
                {
                    OrDash(adapterLabel),
                    typeStatus,
                    ipText,
                    OrDash(n.MacAddress),
                    OrDash(n.DefaultGateway),
                    OrDash(n.DnsServers),
                    string.IsNullOrWhiteSpace(n.LinkSpeed) ? "—" : n.LinkSpeed,
                    n.DhcpEnabled ? loc.Get("common.yes") : loc.Get("common.no")
                };
            }).ToList();

            ctx.DrawTable(
                [loc.Get("net.col.adapter"), loc.Get("net.col.typeStatus"), loc.Get("net.col.ip"), loc.Get("net.col.mac"), loc.Get("net.col.gateway"), loc.Get("net.col.dns"), loc.Get("net.col.linkSpeed"), loc.Get("net.col.dhcp")],
                [0.21, 0.14, 0.16, 0.12, 0.11, 0.12, 0.08, 0.06],
                netRows,
                compact: true);
        }

        if (report.Telemetry is not null)
        {
            bool probeHasData = report.Telemetry.NetworkProbeExecuted ||
                                report.Telemetry.GatewayPingSuccess.HasValue ||
                                report.Telemetry.DnsTcp53Success.HasValue;
            if (probeHasData && (!string.IsNullOrWhiteSpace(report.Telemetry.TestedGateway) || !string.IsNullOrWhiteSpace(report.Telemetry.TestedDnsServer)))
            {
                string okWord = loc.LanguageCode == "tr-TR" ? "Erişilebilir" : "Reachable";
                string gwVal = report.Telemetry.GatewayPingSuccess == true
                    ? $"{report.Telemetry.TestedGateway} ({okWord}, {report.Telemetry.GatewayPingMs} ms)"
                    : $"{report.Telemetry.TestedGateway} ({loc.Get("common.unavailable")})";
                string dnsVal = report.Telemetry.DnsTcp53Success == true
                    ? $"{report.Telemetry.TestedDnsServer}:53 ({okWord})"
                    : $"{report.Telemetry.TestedDnsServer}:53 ({loc.Get("common.unavailable")})";
                ctx.DrawKeyValueGrid([
                    (loc.Get("net.probeStatus"), loc.Get("net.probePerformed")),
                    (loc.Get("health.gatewayPing"), gwVal),
                    (loc.Get("health.dnsCheck"), dnsVal)
                ]);
            }
            else if (!report.Telemetry.NetworkProbeExecuted)
            {
                ctx.DrawKeyValueGrid([(loc.Get("net.probeStatus"), loc.Get("net.probeSkipped"))]);
            }
        }

        // 8. Peripherals (Advanced mode)
        if (report.Peripherals is not null)
        {
            RenderPeripheralsSection(ctx, report.Peripherals, loc);
        }

        // 9. Findings & Recommendations (Advanced mode)
        if (report.Health is not null)
        {
            RenderFindingsAndRecommendations(ctx, report.Health, loc);
        }

        // 10. Installed Applications Appendix
        RenderInstalledSoftwareSection(ctx, report, loc);

        // 11. Collection Warnings & Standards Disclaimer
        ctx.EnsureSpace(58);
        if (report.Warnings.Count == 0)
        {
            ctx.DrawNoticeStrip($"{loc.Get("health.warningsTitle")}: {loc.Get("health.noCollectionWarnings")}");
        }
        else
        {
            ctx.DrawSectionHeading($"{loc.Get("health.warningsTitle")} ({report.Warnings.Count})");
            var warnRows = report.Warnings.Select(w => new[] { w.Category, w.FieldName, w.Reason }).ToList();
            ctx.DrawTable(["Category", "Field", "Details"], [0.16, 0.24, 0.60], warnRows, compact: true);
        }

        ctx.DrawParagraph(loc.Get("common.standardsDisclaimer"), MutedColor, fontSize: 7.5);

        // Stamp page numbers ("Page X / Y") across all pages
        ctx.FinalizePageFooters();
    }

    private static void RenderHealthSection(PdfFlowContext ctx, HealthAnalysisResult health, ILocalizer loc)
    {
        ctx.DrawSectionHeading(loc.Get("nav.section.health"));
        ctx.EnsureSpace(96);

        bool insufficient = !health.HasMeasuredScore ||
            health.StatusCategoryKey.Equals("insufficient", StringComparison.OrdinalIgnoreCase);
        XColor scoreColor = insufficient ? MutedColor : ResolveScoreColor(health.OverallScore);
        string statusText = insufficient
            ? (string.IsNullOrWhiteSpace(health.StatusCategoryLabel) ? health.ScoreBandLabel : health.StatusCategoryLabel)
            : (!string.IsNullOrWhiteSpace(health.StatusCategoryLabel)
                ? $"{health.ScoreBandLabel} ({health.StatusCategoryLabel})"
                : health.ScoreBandLabel);
        string scoreDisplay = insufficient ? "—" : $"{health.OverallScore} / 100";

        // Top summary card row: Score box + Category bars
        double cardTop = ctx.Y;
        double leftW = 155;
        double gap = 10;
        double rightW = ctx.ContentWidth - leftW - gap;

        int barRows = Math.Max(health.Categories.Count, 4);
        double cardH = Math.Max(92, 24 + barRows * 14.5);
        ctx.EnsureSpace(cardH + 8);
        cardTop = ctx.Y;

        // Left score card
        ctx.DrawRoundedCard(ctx.MarginLeft, cardTop, leftW, cardH, SurfaceAltColor, BorderSoftColor);
        ctx.DrawText(ReportTextCasing.ToUpperForLanguage(loc.Get("health.overallScore"), loc.LanguageCode), ctx.MarginLeft + 10, cardTop + 10, leftW - 20, 7.2, bold: true, MutedColor);
        ctx.DrawText(scoreDisplay, ctx.MarginLeft + 10, cardTop + 26, leftW - 20, 20, bold: true, scoreColor);
        ctx.DrawText(statusText, ctx.MarginLeft + 10, cardTop + 52, leftW - 20, 8.5, bold: true, TextColor);
        ctx.DrawText($"{loc.Get("health.dataCoverage")}: {health.DataCoverageSummary}", ctx.MarginLeft + 10, cardTop + 68, leftW - 20, 7.2, bold: false, MutedColor);

        // Right category scores card
        double rx = ctx.MarginLeft + leftW + gap;
        ctx.DrawRoundedCard(rx, cardTop, rightW, cardH, SurfaceAltColor, BorderSoftColor);
        ctx.DrawText(loc.Get("health.categoryScores"), rx + 10, cardTop + 9, rightW - 20, 8.5, bold: true, NavyColor);

        double by = cardTop + 24;
        foreach (CategoryScore cat in health.Categories)
        {
            double labelW = 125;
            double valW = 58;
            double trackX = rx + 10 + labelW;
            double trackW = Math.Max(40, rightW - 20 - labelW - valW - 8);

            ctx.DrawText(cat.DisplayName, rx + 10, by, labelW - 4, 7.6, bold: false, TextColor);
            ctx.Gfx.DrawRectangle(new XSolidBrush(BorderSoftColor), trackX, by + 3, trackW, 5.5);
            if (cat.Score.HasValue)
            {
                double fillW = trackW * Math.Clamp(cat.Score.Value, 0, 100) / 100.0;
                ctx.Gfx.DrawRectangle(new XSolidBrush(ResolveScoreColor(cat.Score.Value)), trackX, by + 3, fillW, 5.5);
            }
            ctx.DrawText(cat.Summary, trackX + trackW + 6, by, valW, 7.4, bold: true, cat.Score.HasValue ? TextColor : MutedColor);
            by += 13.8;
        }

        ctx.Y = cardTop + cardH + 8;

        if (health.ImpactFactors.Count > 0)
        {
            ctx.DrawSubHeading(loc.Get("health.factors"));
            foreach (string factor in health.ImpactFactors)
            {
                ctx.DrawParagraph("• " + factor, TextColor, fontSize: 8.2);
            }
        }
    }

    private static void RenderDiagnosticsSection(PdfFlowContext ctx, FullDeviceReport report, ILocalizer loc)
    {
        HealthTelemetryData t = report.Telemetry!;
        ctx.DrawSectionHeading(loc.Get("diag.sectionTitle"));

        // 1. 30-Day Event Log Metrics Strip
        var diagKpis = new List<(string Label, string Value, string Sub, XColor? Accent)>
        {
            (loc.Get("diag.kpi.critical"), FormatCount(t.CriticalEventCount30d, loc), loc.Format("diag.windowDays", t.EventLogWindowDays), t.CriticalEventCount30d is > 0 ? ErrFg : OkFg),
            (loc.Get("diag.kpi.shutdowns"), FormatCount(t.KernelPowerOrBugCheckCount, loc), $"{loc.Get("diag.bsodEvents")}: {FormatCount(t.BsodEventCount, loc)}", t.KernelPowerOrBugCheckCount is > 0 ? WarnFg : OkFg),
            (loc.Get("diag.kpi.storage"), FormatCount(t.DiskErrorEventCount, loc), $"{loc.Get("diag.wheaEvents")}: {FormatCount(t.WheaErrorEventCount, loc)}", (t.DiskErrorEventCount is > 0 || t.WheaErrorEventCount is > 0) ? WarnFg : OkFg),
            (loc.Get("diag.kpi.services"), FormatCount(t.ServiceCrashEventCount, loc), $"{loc.Get("diag.displayResets")}: {FormatCount(t.DisplayDriverResetCount, loc)}", t.ServiceCrashEventCount is > 0 ? WarnFg : OkFg)
        };
        ctx.DrawKpiCards(diagKpis, columns: 4);

        // 2. BSOD / Minidump & Windows Update & Pending Reboot summary
        CrashDumpSummary cd = t.CrashDumps;
        WindowsUpdateStatusInfo wu = t.WindowsUpdateStatus;
        PendingRebootDetail pr = t.PendingRebootInfo;

        string dumpSummary = !cd.MinidumpFolderAccessible
            ? loc.Get("diag.dumpAccessDenied")
            : (cd.TotalDumpCount == 0 && !cd.HasMemoryDmp
                ? loc.Get("diag.dumpNone")
                : $"{loc.Format("diag.dumpCountSummary", cd.TotalDumpCount, cd.Last30DaysDumpCount)}"
                  + (cd.LatestDumpTime.HasValue ? $" · {loc.Get("diag.latest")}: {cd.LatestDumpTime.Value.ToLocalTime():yyyy-MM-dd HH:mm}" : string.Empty)
                  + (cd.HasMemoryDmp ? $" · MEMORY.DMP ({cd.MemoryDmpSizeMb:0.#} MB)" : string.Empty));

        string pendingUpdText = wu.PendingUpdatesReliability == DataReliability.Verified && wu.PendingUpdateCount.HasValue
            ? (wu.PendingUpdateCount.Value == 0 ? loc.Get("diag.wuNonePending") : loc.Format("diag.wuPendingCount", wu.PendingUpdateCount.Value))
            : loc.Get("diag.undetected");

        string wuLastText = wu.LastSuccessfulUpdateDate.HasValue
            ? $"{wu.LastSuccessfulUpdateDate.Value.ToLocalTime():yyyy-MM-dd}" + (string.IsNullOrWhiteSpace(wu.LastSuccessfulUpdateTitle) ? string.Empty : $" ({wu.LastSuccessfulUpdateTitle})")
            : OrFallback(t.WindowsUpdateSummaryText, loc.Get("diag.undetected"));

        string wuDeltaText = wu.DaysBetweenCheckAndInstall.HasValue
            ? loc.Format("diag.wuCheckInstallDelta", wu.DaysBetweenCheckAndInstall.Value)
            : loc.Get("diag.undetected");

        string rebootDetailText = pr.IsRebootPending
            ? $"{loc.Get("common.yes")} ({string.Join(", ", pr.Reasons)})"
            : loc.Get("common.no");
        if (pr.PendingFileRenameCount > 0)
        {
            rebootDetailText += $" · PendingFileRenameOperations: {pr.PendingFileRenameCount}";
        }

        ctx.DrawKeyValueGrid(
        [
            (loc.Get("diag.bsodMinidump"), dumpSummary),
            (loc.Get("diag.wuLastSuccess"), wuLastText),
            (loc.Get("diag.wuCurrentBuild"), OrFallback(report.Core.OsBuildNumber, loc.Get("diag.undetected"))),
            (loc.Get("diag.wuInstalledKbCount"), wu.TotalInstalledKbCount > 0 ? wu.TotalInstalledKbCount.ToString(CultureInfo.InvariantCulture) : loc.Get("diag.undetected")),
            (loc.Get("diag.wuPending"), pendingUpdText),
            (loc.Get("diag.wuCheckDelta"), wuDeltaText),
            (loc.Get("diag.pendingRebootDetail"), rebootDetailText)
        ]);

        if (!string.IsNullOrWhiteSpace(cd.Note))
        {
            ctx.DrawParagraph(cd.Note, MutedColor, fontSize: 7.6);
        }

        // Dump files table if any found
        if (cd.DumpFiles.Count > 0)
        {
            ctx.DrawSubHeading(loc.Get("diag.dumpTableTitle"));
            var dumpRows = cd.DumpFiles.Take(10).Select(d => new[]
            {
                d.FileName,
                d.Kind,
                d.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                $"{d.SizeMb:0.##} MB",
                d.WithinLast30Days ? loc.Get("common.yes") : loc.Get("common.no"),
                OrDash(d.AnalysisNote)
            }).ToList();
            ctx.DrawTable(
                [loc.Get("diag.dump.col.file"), loc.Get("diag.dump.col.type"), loc.Get("diag.dump.col.date"), loc.Get("diag.dump.col.size"), loc.Get("diag.dump.col.last30"), loc.Get("diag.dump.col.status")],
                [0.24, 0.13, 0.15, 0.10, 0.10, 0.28],
                dumpRows,
                compact: true);
        }

        // Recent Installed KB Updates table (top 8)
        if (wu.RecentInstalledUpdates.Count > 0)
        {
            ctx.DrawSubHeading(loc.Get("diag.kbTableTitle"));
            var kbRows = wu.RecentInstalledUpdates.Take(8).Select(k => new[]
            {
                OrDash(k.HotFixId),
                OrDash(k.Description),
                OrDash(k.InstalledOn)
            }).ToList();
            ctx.DrawTable(
                [loc.Get("diag.kb.col.id"), loc.Get("diag.kb.col.desc"), loc.Get("diag.kb.col.date")],
                [0.20, 0.58, 0.22],
                kbRows,
                compact: true);
        }

        // Recent Important 30-Day Events Table (top 20)
        if (t.RecentImportantEvents.Count > 0)
        {
            ctx.DrawSubHeading($"{loc.Get("diag.eventsTableTitle")} ({t.RecentImportantEvents.Count})");
            var evRows = t.RecentImportantEvents.Take(20).Select(e => new[]
            {
                e.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                e.Level,
                e.Category,
                $"{e.Source} (#{e.EventId})",
                OrDash(e.MessageSummary)
            }).ToList();
            ctx.DrawTable(
                [loc.Get("diag.ev.col.time"), loc.Get("diag.ev.col.level"), loc.Get("diag.ev.col.category"), loc.Get("diag.ev.col.source"), loc.Get("diag.ev.col.summary")],
                [0.15, 0.09, 0.14, 0.22, 0.40],
                evRows,
                compact: true);
        }
        else
        {
            ctx.DrawParagraph(loc.Get("diag.noImportantEvents"), MutedColor, fontSize: 8.2);
        }
    }

    private static void RenderPeripheralsSection(PdfFlowContext ctx, PeripheralInventoryData p, ILocalizer loc)
    {
        ctx.DrawSectionHeading(loc.Get("nav.section.peripherals"));
        bool any = false;

        if (p.Monitors.Count > 0)
        {
            any = true;
            ctx.DrawSubHeading(loc.Get("periph.monitors"));
            var rows = p.Monitors.Select(m => new[]
            {
                OrDash(m.Model),
                OrDash(m.Manufacturer),
                OrDash(m.SerialNumber),
                OrDash(m.Resolution),
                OrDash(m.RefreshRateHz),
                OrDash(m.ConnectionType)
            }).ToList();
            ctx.DrawTable(
                [loc.Get("periph.col.model"), loc.Get("periph.col.manufacturer"), loc.Get("periph.col.serial"), loc.Get("periph.col.resolution"), loc.Get("periph.col.refreshRate"), loc.Get("periph.col.connection")],
                [0.25, 0.16, 0.18, 0.16, 0.10, 0.15],
                rows,
                compact: true);
        }

        var allPeriphs = new List<PeripheralDevice>();
        allPeriphs.AddRange(p.PowerAndDocks);
        allPeriphs.AddRange(p.Keyboards);
        allPeriphs.AddRange(p.Mice);
        allPeriphs.AddRange(p.OtherPeripherals);

        if (allPeriphs.Count > 0)
        {
            any = true;
            ctx.DrawSubHeading(loc.Get("periph.summary"));
            var rows = allPeriphs.Take(45).Select(d => new[]
            {
                OrDash(d.Category),
                OrDash(d.Model),
                OrDash(d.Manufacturer),
                OrDash(d.ConnectionType),
                OrDash(d.Status)
            }).ToList();
            ctx.DrawTable(
                [loc.Get("periph.col.category"), loc.Get("periph.col.model"), loc.Get("periph.col.manufacturer"), loc.Get("periph.col.connection"), loc.Get("periph.col.status")],
                [0.16, 0.34, 0.22, 0.14, 0.14],
                rows,
                compact: true);
        }

        if (!any)
        {
            ctx.DrawParagraph(loc.Get("periph.empty"), MutedColor);
        }
    }

    private static void RenderFindingsAndRecommendations(PdfFlowContext ctx, HealthAnalysisResult health, ILocalizer loc)
    {
        ctx.DrawSectionHeading($"{loc.Get("nav.section.findings")} ({health.Findings.Count})");
        if (health.Findings.Count == 0)
        {
            ctx.DrawParagraph(loc.Get("finding.empty"), MutedColor);
            return;
        }

        var rows = health.Findings.Select(f =>
        {
            (_, string sevLabel) = HtmlReportGenerator.MapSeverity(f.Severity, loc);
            return new[]
            {
                sevLabel,
                f.Title,
                f.Component,
                f.CurrentValue,
                f.Recommendation
            };
        }).ToList();

        ctx.DrawTable(
            [loc.Get("finding.col.severity"), loc.Get("finding.col.title"), loc.Get("finding.col.component"), loc.Get("finding.col.current"), loc.Get("finding.col.recommendation")],
            [0.11, 0.22, 0.15, 0.17, 0.35],
            rows,
            compact: true,
            severityColumnIndex: 0);
    }

    private static void RenderInstalledSoftwareSection(PdfFlowContext ctx, FullDeviceReport report, ILocalizer loc)
    {
        List<InstalledSoftwareInfo> software = report.Core.InstalledSoftware;
        if (!report.HasSoftwareInventory)
        {
            ctx.DrawSectionHeading(loc.Get("nav.section.software"));
            ctx.DrawParagraph(loc.Get("software.notIncluded"), MutedColor);
            return;
        }

        ctx.DrawSectionHeading($"{loc.Get("nav.section.software")} ({software.Count})");
        if (software.Count == 0)
        {
            ctx.DrawParagraph(loc.Get("software.empty"), MutedColor);
            return;
        }

        SoftwareInventorySummary swSummary = Core.Services.SoftwareCategorizer.BuildSummary(software);

        ctx.DrawKpiCards(
        [
            (loc.Get("software.summary.total"), swSummary.TotalCount.ToString(CultureInfo.InvariantCulture), loc.Format("software.summary.scopeSplit", swSummary.SystemScopeCount, swSummary.UserScopeCount), AccentColor),
            ("64-bit / 32-bit", $"{swSummary.Count64Bit} / {swSummary.Count32Bit}", swSummary.CountUnknownArch > 0 ? $"+{swSummary.CountUnknownArch} N/A" : string.Empty, null),
            (loc.Get("software.summary.publishers"), swSummary.UniquePublisherCount.ToString(CultureInfo.InvariantCulture), string.Empty, null),
            (loc.Get("software.summary.withVersion"), $"{swSummary.WithVersionCount} / {swSummary.TotalCount}", string.Empty, null)
        ], columns: 4);

        if (swSummary.CategoryCounts.Count > 0)
        {
            string catSummaryLine = string.Join("  ·  ", swSummary.CategoryCounts.Select(kv => $"{Core.Services.SoftwareCategorizer.DisplayCategory(kv.Key, loc)}: {kv.Value}"));
            ctx.DrawNoticeStrip($"{loc.Get("software.summary.categories")}: {catSummaryLine}");
        }

        List<(string Publisher, int Count)> topPublishers = Core.Services.SoftwareCategorizer.TopPublishers(software, 6);
        if (topPublishers.Count > 0)
        {
            ctx.DrawNoticeStrip($"{loc.Get("software.summary.topPublishers")}: {string.Join("  ·  ", topPublishers.Select(p => $"{p.Publisher}: {p.Count}"))}");
        }

        var rows = new List<string[]>(software.Count);
        for (int i = 0; i < software.Count; i++)
        {
            InstalledSoftwareInfo app = software[i];
            string category = Core.Services.SoftwareCategorizer.DisplayCategory(Core.Services.SoftwareCategorizer.ResolveCategory(app), loc);
            rows.Add(
            [
                (i + 1).ToString(CultureInfo.InvariantCulture),
                app.Name,
                category,
                OrDash(app.Version),
                OrDash(app.Publisher),
                OrDash(app.InstallDate),
                OrDash(Core.Services.SoftwareCategorizer.NormalizeArchitecture(app.Architecture))
            ]);
        }

        ctx.DrawTable(
            ["#", loc.Get("software.col.name"), loc.Get("software.col.category"), loc.Get("software.col.version"), loc.Get("software.col.publisher"), loc.Get("software.col.installDate"), loc.Get("software.col.arch")],
            [0.04, 0.28, 0.16, 0.13, 0.20, 0.10, 0.09],
            rows,
            compact: true);
    }

    internal static XImage? TryLoadLogoImage()
    {
        byte[]? bytes = LogoPngBytes.Value;
        if (bytes is null || bytes.Length == 0) return null;
        try
        {
            return XImage.FromStream(new MemoryStream(bytes, writable: false));
        }
        catch
        {
            return null;
        }
    }

    private static byte[]? LoadEmbeddedLogoBytes()
    {
        try
        {
            Assembly asm = typeof(PdfReportGenerator).Assembly;
            using Stream? stream = asm.GetManifestResourceStream("ITDeviceReporting.Reporting.logo-64.png");
            if (stream is null) return null;
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return ms.ToArray();
        }
        catch
        {
            return null;
        }
    }

    internal static string ResolveDocumentTitle(FullDeviceReport report, ILocalizer loc) => report.Mode switch
    {
        ReportMode.OnePageSummary => loc.Get("report.onePageTitle"),
        ReportMode.Advanced => loc.Get("report.advancedTitle"),
        _ => loc.Get("report.standardTitle")
    };

    internal static string ResolveSecurityPostureText(FullDeviceReport report, ILocalizer loc, out XColor color)
    {
        SecuritySummary s = report.Core.Security;
        if (s.AntivirusActive == false || report.Health?.CriticalCount > 0)
        {
            color = ErrFg;
            return loc.Get("overview.securityRisk");
        }
        if (s.BitLockerProtected == false || s.SecureBootEnabled == false || report.Health?.HighCount > 0)
        {
            color = WarnFg;
            return loc.Get("overview.securityAttention");
        }
        color = OkFg;
        return loc.Get("overview.securityGood");
    }

    internal static XColor ResolveScoreColor(int score) => score switch
    {
        >= 90 => XColor.FromArgb(21, 128, 61),
        >= 75 => XColor.FromArgb(2, 132, 199),
        >= 60 => XColor.FromArgb(217, 119, 6),
        >= 40 => XColor.FromArgb(234, 88, 12),
        _ => XColor.FromArgb(220, 38, 38)
    };

    internal static string LocalizeDiskHealth(string raw, ILocalizer loc)
    {
        if (string.IsNullOrWhiteSpace(raw)) return loc.Get("common.unknown");
        if (raw.Equals("Healthy", StringComparison.OrdinalIgnoreCase) || raw.Equals("OK", StringComparison.OrdinalIgnoreCase))
            return loc.Get("common.healthy");
        if (raw.Equals("Warning", StringComparison.OrdinalIgnoreCase))
            return loc.Get("common.warning");
        if (raw.Equals("Unhealthy", StringComparison.OrdinalIgnoreCase))
            return loc.Get("common.critical");
        return loc.Get("common.unknown");
    }

    internal static string FormatCount(int? value, ILocalizer loc) =>
        value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : loc.Get("diag.undetected");

    internal static string OrDash(string? s) => string.IsNullOrWhiteSpace(s) ? "—" : s.Trim();
    internal static string OrFallback(string? s, string fallback) => string.IsNullOrWhiteSpace(s) ? fallback : s.Trim();

    /// <summary>
    /// Breaks text into lines that fit the width. Text that needs more than <paramref name="maxLines"/> lines ends with
    /// an ellipsis, so a shortened value never looks complete.
    /// </summary>
    internal static List<string> WrapText(XGraphics gfx, string text, XFont font, double maxWidth, int maxLines = 100)
    {
        var result = new List<string>();
        if (string.IsNullOrEmpty(text) || maxWidth <= 8)
        {
            result.Add(string.Empty);
            return result;
        }

        string cleaned = text.Replace("\r\n", "\n").Replace('\r', '\n');
        foreach (string para in cleaned.Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(para))
            {
                result.Add(string.Empty);
                continue;
            }

            string[] words = para.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var current = new StringBuilder();

            foreach (string word in words)
            {
                string candidate = current.Length == 0 ? word : current + " " + word;
                if (gfx.MeasureString(candidate, font).Width <= maxWidth)
                {
                    current.Clear();
                    current.Append(candidate);
                }
                else
                {
                    if (current.Length > 0)
                    {
                        result.Add(current.ToString());
                        current.Clear();
                    }

                    // If a single token is wider than the column, break cleanly by character
                    if (gfx.MeasureString(word, font).Width > maxWidth)
                    {
                        var chunk = new StringBuilder();
                        foreach (char ch in word)
                        {
                            string next = chunk.ToString() + ch;
                            if (gfx.MeasureString(next, font).Width > maxWidth && chunk.Length > 0)
                            {
                                result.Add(chunk.ToString());
                                chunk.Clear();
                            }
                            chunk.Append(ch);
                        }
                        if (chunk.Length > 0)
                        {
                            current.Append(chunk);
                        }
                    }
                    else
                    {
                        current.Append(word);
                    }
                }
            }

            if (current.Length > 0)
            {
                result.Add(current.ToString());
            }
        }

        if (result.Count == 0) result.Add(string.Empty);
        if (result.Count > maxLines)
        {
            result.RemoveRange(maxLines, result.Count - maxLines);
            result[^1] = WithEllipsis(gfx, result[^1], font, maxWidth);
        }
        return result;
    }

    private static string WithEllipsis(XGraphics gfx, string line, XFont font, double maxWidth)
    {
        string text = line.TrimEnd();
        while (text.Length > 0 && gfx.MeasureString(text + "…", font).Width > maxWidth)
        {
            int cut = text.Length > 1 && char.IsLowSurrogate(text[^1]) ? 2 : 1;
            text = text[..^cut].TrimEnd();
        }
        return text + "…";
    }

    public static bool IsValidPdfFile(string filePath)
    {
        try
        {
            if (!File.Exists(filePath)) return false;
            var fi = new FileInfo(filePath);
            if (fi.Length < 100) return false;
            byte[] header = new byte[5];
            using FileStream fs = File.OpenRead(filePath);
            int read = fs.Read(header, 0, 5);
            return read == 5 && Encoding.ASCII.GetString(header) == "%PDF-";
        }
        catch
        {
            return false;
        }
    }

    public static int CountPdfPages(string pdfFilePath)
    {
        if (!IsValidPdfFile(pdfFilePath)) return 0;
        try
        {
            using PdfDocument doc = PdfReader.Open(pdfFilePath, PdfDocumentOpenMode.Import);
            return doc.PageCount;
        }
        catch
        {
            string raw = Encoding.Latin1.GetString(File.ReadAllBytes(pdfFilePath));
            return PdfPageRegex().Count(raw);
        }
    }

    [GeneratedRegex(@"/Type\s*/Page\b(?!\s*s)")]
    private static partial Regex PdfPageRegex();

    private sealed class PdfFlowContext : IDisposable
    {
        public const double PageW = 595.28;
        public const double PageH = 841.89;
        public double MarginLeft { get; } = 30;
        public double MarginRight { get; } = 30;
        public double MarginTop { get; } = 36;
        public double MarginBottom { get; } = 36;
        public double ContentWidth => PageW - MarginLeft - MarginRight;
        public double BottomLimit => PageH - MarginBottom;

        private readonly PdfDocument _doc;
        private readonly FullDeviceReport _report;
        private readonly ILocalizer _loc;
        private readonly List<(PdfPage Page, XGraphics Gfx)> _pages = [];
        private readonly XImage? _logo;

        public XGraphics Gfx { get; private set; } = null!;
        public double Y { get; set; }

        public PdfFlowContext(PdfDocument doc, FullDeviceReport report, ILocalizer loc)
        {
            _doc = doc;
            _report = report;
            _loc = loc;
            _logo = TryLoadLogoImage();
            AddPage(isFirst: true);
        }

        private void AddPage(bool isFirst)
        {
            PdfPage page = _doc.AddPage();
            page.Size = PageSize.A4;
            XGraphics gfx = XGraphics.FromPdfPage(page);
            _pages.Add((page, gfx));
            Gfx = gfx;

            if (isFirst)
            {
                Y = 22;
            }
            else
            {
                // Clean running header on continuation pages
                var fontSmallBold = new XFont(PdfFontResolver.SansFamily, 7.6, XFontStyleEx.Bold);
                var fontSmall = new XFont(PdfFontResolver.SansFamily, 7.6, XFontStyleEx.Regular);
                Gfx.DrawString($"{_loc.Get("app.name")} v{_report.AppVersion} — {_report.ComputerName}", fontSmallBold, new XSolidBrush(NavyColor), MarginLeft, 22);
                string modeName = _report.Mode == ReportMode.Advanced ? _loc.Get("mode.advanced.title") : _loc.Get("mode.standard.title");
                Gfx.DrawString(modeName, fontSmall, new XSolidBrush(MutedColor), new XRect(MarginLeft, 14, ContentWidth, 12), XStringFormats.CenterRight);
                Gfx.DrawLine(new XPen(BorderSoftColor, 0.75), MarginLeft, 28, PageW - MarginRight, 28);
                Y = MarginTop;
            }
        }

        public void EnsureSpace(double neededHeight)
        {
            if (Y + neededHeight > BottomLimit)
            {
                AddPage(isFirst: false);
            }
        }

        public void DrawCoverBanner()
        {
            double bannerH = 54;
            DrawRoundedRect(Gfx, MarginLeft, Y, ContentWidth, bannerH, 8, new XSolidBrush(NavyColor), null);

            double textX = MarginLeft + 14;
            if (_logo is not null)
            {
                DrawRoundedRect(Gfx, MarginLeft + 11, Y + 9, 36, 36, 6, new XSolidBrush(NavyLightColor), null);
                Gfx.DrawImage(_logo, MarginLeft + 14, Y + 12, 30, 30);
                textX = MarginLeft + 56;
            }

            var titleFont = new XFont(PdfFontResolver.SansFamily, 13.5, XFontStyleEx.Bold);
            var subFont = new XFont(PdfFontResolver.SansFamily, 8.2, XFontStyleEx.Regular);
            var pillFont = new XFont(PdfFontResolver.SansFamily, 7.6, XFontStyleEx.Bold);

            Gfx.DrawString(ResolveDocumentTitle(_report, _loc), titleFont, XBrushes.White, textX, Y + 22);
            string sub = $"{_loc.Get("app.fullTitle")} · v{_report.AppVersion} · {_report.ComputerName}";
            Gfx.DrawString(sub, subFont, new XSolidBrush(XColor.FromArgb(203, 213, 225)), textX, Y + 38);

            string dateBadge = _report.GeneratedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            double badgeW = Gfx.MeasureString(dateBadge, pillFont).Width + 16;
            double bx = MarginLeft + ContentWidth - badgeW - 12;
            DrawRoundedRect(Gfx, bx, Y + 17, badgeW, 19, 9, new XSolidBrush(NavyLightColor), new XPen(SkyColor, 0.75));
            Gfx.DrawString(dateBadge, pillFont, new XSolidBrush(SkyColor), new XRect(bx, Y + 17, badgeW, 19), XStringFormats.Center);

            Y += bannerH + 10;
        }

        public void DrawNoticeStrip(string text)
        {
            EnsureSpace(24);
            var font = new XFont(PdfFontResolver.SansFamily, 7.8, XFontStyleEx.Regular);
            List<string> lines = WrapText(Gfx, text, font, ContentWidth - 18, maxLines: 3);
            double h = Math.Max(20, lines.Count * 10.5 + 8);
            DrawRoundedRect(Gfx, MarginLeft, Y, ContentWidth, h, 5, new XSolidBrush(InfoBannerBg), new XPen(InfoBannerBorder, 0.7));
            double ty = Y + 12;
            foreach (string line in lines)
            {
                Gfx.DrawString(line, font, new XSolidBrush(InfoBannerText), MarginLeft + 9, ty);
                ty += 10.5;
            }
            Y += h + 9;
        }

        public void DrawSectionHeading(string title)
        {
            // Keep heading together with at least 48pt of following content (orphan protection)
            EnsureSpace(66);
            var font = new XFont(PdfFontResolver.SansFamily, 10.8, XFontStyleEx.Bold);
            Gfx.DrawString(title, font, new XSolidBrush(NavyColor), MarginLeft, Y + 11);
            Gfx.DrawLine(new XPen(AccentColor, 1.25), MarginLeft, Y + 16, MarginLeft + 42, Y + 16);
            Gfx.DrawLine(new XPen(BorderSoftColor, 0.75), MarginLeft + 44, Y + 16, PageW - MarginRight, Y + 16);
            Y += 23;
        }

        public void DrawSubHeading(string title)
        {
            EnsureSpace(42);
            var font = new XFont(PdfFontResolver.SansFamily, 9.0, XFontStyleEx.Bold);
            Gfx.DrawString(title, font, new XSolidBrush(NavyLightColor), MarginLeft, Y + 9);
            Y += 15;
        }

        public void DrawParagraph(string text, XColor color, double fontSize = 8.4)
        {
            var font = new XFont(PdfFontResolver.SansFamily, fontSize, XFontStyleEx.Regular);
            double lineH = fontSize + 3.2;
            List<string> lines = WrapText(Gfx, text, font, ContentWidth, maxLines: 20);
            foreach (string line in lines)
            {
                EnsureSpace(lineH + 2);
                Gfx.DrawString(line, font, new XSolidBrush(color), MarginLeft, Y + fontSize);
                Y += lineH;
            }
            Y += 4;
        }

        public void DrawText(string text, double x, double y, double maxW, double fontSize, bool bold, XColor color)
        {
            var font = new XFont(PdfFontResolver.SansFamily, fontSize, bold ? XFontStyleEx.Bold : XFontStyleEx.Regular);
            List<string> lines = WrapText(Gfx, text, font, maxW, maxLines: 2);
            double cy = y + fontSize;
            foreach (string line in lines)
            {
                Gfx.DrawString(line, font, new XSolidBrush(color), x, cy);
                cy += fontSize + 2.2;
            }
        }

        public void DrawRoundedCard(double x, double y, double w, double h, XColor bg, XColor border)
        {
            DrawRoundedRect(Gfx, x, y, w, h, 6, new XSolidBrush(bg), new XPen(border, 0.7));
        }

        public void DrawKpiCards(List<(string Label, string Value, string Sub, XColor? Accent)> items, int columns)
        {
            double gap = 7;
            double cardW = (ContentWidth - gap * (columns - 1)) / columns;
            var labelFont = new XFont(PdfFontResolver.SansFamily, 6.6, XFontStyleEx.Bold);
            var valFont = new XFont(PdfFontResolver.SansFamily, 8.6, XFontStyleEx.Bold);
            var subFont = new XFont(PdfFontResolver.SansFamily, 7.0, XFontStyleEx.Regular);

            for (int rowStart = 0; rowStart < items.Count; rowStart += columns)
            {
                int count = Math.Min(columns, items.Count - rowStart);
                double rowH = 44;

                var measured = new List<(List<string> ValLines, List<string> SubLines)>(count);
                for (int i = 0; i < count; i++)
                {
                    var item = items[rowStart + i];
                    var vl = WrapText(Gfx, item.Value, valFont, cardW - 14, maxLines: 3);
                    var sl = string.IsNullOrWhiteSpace(item.Sub) ? [] : WrapText(Gfx, item.Sub, subFont, cardW - 14, maxLines: 3);
                    double needed = 16 + vl.Count * 10.5 + (sl.Count > 0 ? sl.Count * 8.8 + 3 : 0) + 6;
                    if (needed > rowH) rowH = needed;
                    measured.Add((vl, sl));
                }

                EnsureSpace(rowH + 6);

                for (int i = 0; i < count; i++)
                {
                    var item = items[rowStart + i];
                    double cx = MarginLeft + i * (cardW + gap);
                    DrawRoundedRect(Gfx, cx, Y, cardW, rowH, 6, new XSolidBrush(SurfaceAltColor), new XPen(BorderSoftColor, 0.7));
                    if (item.Accent.HasValue)
                    {
                        Gfx.DrawRectangle(new XSolidBrush(item.Accent.Value), cx, Y + 5, 2.5, rowH - 10);
                    }

                    Gfx.DrawString(ReportTextCasing.ToUpperForLanguage(item.Label, _loc.LanguageCode), labelFont, new XSolidBrush(MutedColor), cx + 7, Y + 11);
                    double ty = Y + 22;
                    XColor vc = item.Accent ?? TextColor;
                    foreach (string line in measured[i].ValLines)
                    {
                        Gfx.DrawString(line, valFont, new XSolidBrush(vc), cx + 7, ty);
                        ty += 10.5;
                    }
                    foreach (string line in measured[i].SubLines)
                    {
                        Gfx.DrawString(line, subFont, new XSolidBrush(MutedColor), cx + 7, ty);
                        ty += 8.8;
                    }
                }

                Y += rowH + 6;
            }

            Y += 3;
        }

        public void DrawKeyValueGrid(List<(string Key, string Value)> rows)
        {
            double keyW = 152;
            double valW = ContentWidth - keyW;
            var keyFont = new XFont(PdfFontResolver.SansFamily, 8.0, XFontStyleEx.Bold);
            var valFont = new XFont(PdfFontResolver.SansFamily, 8.0, XFontStyleEx.Regular);
            var pen = new XPen(BorderSoftColor, 0.6);

            for (int i = 0; i < rows.Count; i++)
            {
                (string k, string v) = rows[i];
                List<string> kLines = WrapText(Gfx, k, keyFont, keyW - 10, maxLines: 3);
                List<string> vLines = WrapText(Gfx, string.IsNullOrWhiteSpace(v) ? "—" : v, valFont, valW - 12, maxLines: 5);
                int lines = Math.Max(kLines.Count, vLines.Count);
                double rowH = Math.Max(17, lines * 10.4 + 6);

                EnsureSpace(rowH + 2);

                Gfx.DrawRectangle(new XSolidBrush(SurfaceAltColor), MarginLeft, Y, keyW, rowH);
                Gfx.DrawRectangle(i % 2 == 1 ? new XSolidBrush(ZebraColor) : XBrushes.White, MarginLeft + keyW, Y, valW, rowH);
                Gfx.DrawRectangle(pen, MarginLeft, Y, keyW, rowH);
                Gfx.DrawRectangle(pen, MarginLeft + keyW, Y, valW, rowH);

                double ty = Y + 11;
                foreach (string kl in kLines)
                {
                    Gfx.DrawString(kl, keyFont, new XSolidBrush(NavyColor), MarginLeft + 5, ty);
                    ty += 10.4;
                }

                ty = Y + 11;
                foreach (string vl in vLines)
                {
                    Gfx.DrawString(vl, valFont, new XSolidBrush(TextColor), MarginLeft + keyW + 6, ty);
                    ty += 10.4;
                }

                Y += rowH;
            }

            Y += 8;
        }

        public void DrawTable(string[] headers, double[] colRatios, List<string[]> rows, bool compact = false, int severityColumnIndex = -1)
        {
            double fontSize = compact ? 7.3 : 7.8;
            double lineH = compact ? 9.2 : 10.0;
            double padY = compact ? 3.2 : 4.0;
            var hdrFont = new XFont(PdfFontResolver.SansFamily, fontSize, XFontStyleEx.Bold);
            var cellFont = new XFont(PdfFontResolver.SansFamily, fontSize, XFontStyleEx.Regular);
            var boldCellFont = new XFont(PdfFontResolver.SansFamily, fontSize, XFontStyleEx.Bold);
            var pen = new XPen(BorderSoftColor, 0.55);

            double[] colWidths = colRatios.Select(r => ContentWidth * r).ToArray();

            List<List<string>> headerLines = headers.Select((h, c) => WrapText(Gfx, h, hdrFont, colWidths[c] - 8, maxLines: 2)).ToList();
            double hdrH = headerLines.Max(l => l.Count) * lineH + padY * 2 + 2;

            void DrawHeaderRow()
            {
                double cx = MarginLeft;
                for (int c = 0; c < headers.Length; c++)
                {
                    Gfx.DrawRectangle(new XSolidBrush(NavyColor), cx, Y, colWidths[c], hdrH);
                    Gfx.DrawRectangle(new XPen(NavyLightColor, 0.5), cx, Y, colWidths[c], hdrH);
                    double ty = Y + padY + fontSize;
                    foreach (string line in headerLines[c])
                    {
                        Gfx.DrawString(line, hdrFont, XBrushes.White, cx + 4, ty);
                        ty += lineH;
                    }
                    cx += colWidths[c];
                }
                Y += hdrH;
            }

            EnsureSpace(hdrH + 20);
            DrawHeaderRow();

            for (int r = 0; r < rows.Count; r++)
            {
                string[] row = rows[r];
                var wrapped = new List<List<string>>(headers.Length);
                int maxLines = 1;
                for (int c = 0; c < headers.Length; c++)
                {
                    string val = c < row.Length ? (row[c] ?? string.Empty) : string.Empty;
                    List<string> wl = WrapText(Gfx, val, cellFont, colWidths[c] - 8, maxLines: 6);
                    if (wl.Count > maxLines) maxLines = wl.Count;
                    wrapped.Add(wl);
                }

                double rowH = maxLines * lineH + padY * 2;
                if (Y + rowH > BottomLimit)
                {
                    AddPage(isFirst: false);
                    DrawHeaderRow();
                }

                double cx = MarginLeft;
                XBrush bgBrush = r % 2 == 1 ? new XSolidBrush(ZebraColor) : XBrushes.White;

                for (int c = 0; c < headers.Length; c++)
                {
                    XBrush cellBg = bgBrush;
                    XColor cellFg = TextColor;
                    XFont f = cellFont;

                    if (c == severityColumnIndex)
                    {
                        string sevVal = c < row.Length ? row[c] : string.Empty;
                        (XColor sb, XColor sf) = ResolveSeverityColors(sevVal);
                        cellBg = new XSolidBrush(sb);
                        cellFg = sf;
                        f = boldCellFont;
                    }

                    Gfx.DrawRectangle(cellBg, cx, Y, colWidths[c], rowH);
                    Gfx.DrawRectangle(pen, cx, Y, colWidths[c], rowH);

                    double ty = Y + padY + fontSize;
                    foreach (string line in wrapped[c])
                    {
                        Gfx.DrawString(line, f, new XSolidBrush(cellFg), cx + 4, ty);
                        ty += lineH;
                    }

                    cx += colWidths[c];
                }

                Y += rowH;
            }

            Y += 8;
        }

        private static (XColor Bg, XColor Fg) ResolveSeverityColors(string label)
        {
            // Match both ASCII 'I' ("Kritik".ToUpperInvariant() == "KRITIK") and Turkish dotted 'İ' ("KRİTİK")
            string l = label.ToUpperInvariant();
            if (l.Contains("KRITIK") || l.Contains("KRİTİK") || l.Contains("CRITICAL")) return (ErrBg, ErrFg);
            if (l.Contains("YUKSEK") || l.Contains("YÜKSEK") || l.Contains("HIGH")) return (HighBg, HighFg);
            if (l.Contains("ORTA") || l.Contains("MEDIUM")) return (WarnBg, WarnFg);
            if (l.Contains("DUSUK") || l.Contains("DÜŞÜK") || l.Contains("LOW")) return (InfoBg, InfoFg);
            return (NeutralBg, NeutralFg);
        }

        public void FinalizePageFooters()
        {
            int total = _pages.Count;
            var footerFont = new XFont(PdfFontResolver.SansFamily, 7.2, XFontStyleEx.Regular);
            string leftText = $"{_loc.Get("app.name")} v{_report.AppVersion} · {_loc.Get("about.createdBy")} · {_report.GeneratedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}";
            string pageWord = _loc.LanguageCode == "tr-TR" ? "Sayfa" : "Page";

            for (int i = 0; i < total; i++)
            {
                XGraphics gfx = _pages[i].Gfx;
                double lineY = PageH - 25;
                gfx.DrawLine(new XPen(BorderSoftColor, 0.65), MarginLeft, lineY, PageW - MarginRight, lineY);
                gfx.DrawString(leftText, footerFont, new XSolidBrush(MutedColor), MarginLeft, PageH - 13);
                string pageNum = $"{pageWord} {i + 1} / {total}";
                gfx.DrawString(pageNum, footerFont, new XSolidBrush(MutedColor), new XRect(MarginLeft, PageH - 22, ContentWidth, 14), XStringFormats.CenterRight);
            }
        }

        public void Dispose()
        {
            foreach ((_, XGraphics gfx) in _pages)
            {
                gfx.Dispose();
            }
            _logo?.Dispose();
        }
    }

    internal static void DrawRoundedRect(XGraphics gfx, double x, double y, double w, double h, double r, XBrush? fill, XPen? stroke)
    {
        var path = new XGraphicsPath();
        double d = r * 2;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();

        if (fill is not null && stroke is not null)
        {
            gfx.DrawPath(stroke, fill, path);
        }
        else if (fill is not null)
        {
            gfx.DrawPath(fill, path);
        }
        else if (stroke is not null)
        {
            gfx.DrawPath(stroke, path);
        }
    }
}
