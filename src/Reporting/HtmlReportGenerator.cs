using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using ITDeviceReporting.Core.Interfaces;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.Reporting;

public sealed partial class HtmlReportGenerator : IReportGenerator
{
    private static readonly Lazy<string> EmbeddedLogoDataUri = new(LoadEmbeddedLogoDataUri);

    public string Extension => ".html";

    public string Generate(FullDeviceReport report, ILocalizer loc, string outputFilePath)
    {
        using IDisposable culture = ReportCulture.Use(loc);
        string html = BuildHtml(report, loc);
        PathSecurity.AtomicWriteAllText(outputFilePath, html, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return outputFilePath;
    }

    private static string LoadEmbeddedLogoDataUri()
    {
        try
        {
            Assembly asm = typeof(HtmlReportGenerator).Assembly;
            using Stream? stream = asm.GetManifestResourceStream("ITDeviceReporting.Reporting.logo-64.png");
            if (stream is null) return string.Empty;
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
        }
        catch
        {
            return string.Empty;
        }
    }

    public string BuildHtml(FullDeviceReport report, ILocalizer loc)
    {
        if (report.Mode == ReportMode.OnePageSummary)
        {
            return BuildOnePageSummaryHtml(report, loc);
        }

        bool adv = report.Mode == ReportMode.Advanced;
        string langAttr = report.LanguageCode.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en" : "tr";
        string title = adv ? loc.Get("report.advancedTitle") : loc.Get("report.standardTitle");
        string e(string? v) => SafeTextEncoder.HtmlEncode(string.IsNullOrWhiteSpace(v) ? loc.Get("common.unavailable") : v);

        var sb = new StringBuilder(32768);
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine($"<html lang=\"{langAttr}\">");
        sb.AppendLine("<head>");
        sb.AppendLine("<meta charset=\"UTF-8\">");
        string scriptBody = EmbeddedJs.Replace("\r\n", "\n");
        string scriptHash = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(scriptBody)));
        sb.AppendLine($"<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; img-src data:; style-src 'unsafe-inline'; script-src 'sha256-{scriptHash}';\">");
        sb.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1.0\">");
        sb.AppendLine($"<title>{e(title)} — {e(report.ComputerName)}</title>");
        sb.AppendLine("<style>");
        sb.AppendLine(EmbeddedCss);
        string pageLabel = loc.LanguageCode.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "Page" : "Sayfa";
        sb.AppendLine($"@page {{ size: A4 portrait; margin: 14mm 12mm 16mm 12mm; @bottom-left {{ content: \"{SafeTextEncoder.CssStringEscape(loc.Get("app.fullTitle"))} · {SafeTextEncoder.CssStringEscape(report.ComputerName)}\"; font-family: 'Segoe UI', Arial, sans-serif; font-size: 8pt; color: #64748B; }} @bottom-right {{ content: \"{pageLabel} \" counter(page) \" / \" counter(pages); font-family: 'Segoe UI', Arial, sans-serif; font-size: 8pt; color: #475569; font-weight: 600; }} }}");
        sb.AppendLine("</style>");
        sb.AppendLine("</head>");
        sb.AppendLine("<body>");

        // Header Banner
        sb.AppendLine("<header class=\"topbar\">");
        sb.AppendLine("  <div class=\"topbar-inner\">");
        sb.AppendLine("    <div class=\"brand\">");
        string logoUri = EmbeddedLogoDataUri.Value;
        if (!string.IsNullOrEmpty(logoUri))
        {
            sb.AppendLine($"      <div class=\"brand-logo\"><img src=\"{logoUri}\" alt=\"\" width=\"40\" height=\"40\"></div>");
        }
        else
        {
            sb.AppendLine("      <div class=\"brand-mark\" aria-hidden=\"true\">IT</div>");
        }
        sb.AppendLine("      <div>");
        sb.AppendLine($"        <h1>{e(title)}</h1>");
        sb.AppendLine($"        <p class=\"subtitle\">{e(loc.Get("app.fullTitle"))} · v{e(report.AppVersion)} · {e(report.ComputerName)}</p>");
        sb.AppendLine("      </div>");
        sb.AppendLine("    </div>");
        sb.AppendLine("    <div class=\"topbar-actions no-print\">");
        sb.AppendLine($"      <input id=\"globalSearch\" type=\"search\" class=\"search-input\" placeholder=\"{e(loc.Get("overview.searchPlaceholder"))}\" aria-label=\"{e(loc.Get("overview.searchPlaceholder"))}\">");
        sb.AppendLine($"      <button type=\"button\" id=\"btnPrintReport\" class=\"btn-print\">{e(loc.Get("overview.printButton"))}</button>");
        sb.AppendLine("    </div>");
        sb.AppendLine("  </div>");

        // Sticky Navigation Bar
        sb.AppendLine("  <nav class=\"sticky-nav no-print\" aria-label=\"Report Sections\">");
        sb.AppendLine("    <div class=\"nav-inner\">");
        AppendNavLink(sb, "overview", loc.Get("nav.section.overview"), true);
        AppendNavLink(sb, "device", loc.Get("nav.section.device"));
        AppendNavLink(sb, "os", loc.Get("nav.section.os"));
        AppendNavLink(sb, "hardware", loc.Get("nav.section.hardware"));
        if (adv) AppendNavLink(sb, "peripherals", loc.Get("nav.section.peripherals"));
        if (adv && report.Health is not null) AppendNavLink(sb, "health", loc.Get("nav.section.health"));
        if (adv && report.Telemetry is not null) AppendNavLink(sb, "diagnostics", loc.Get("diag.navLabel"));
        AppendNavLink(sb, "security", loc.Get("nav.section.security"));
        AppendNavLink(sb, "network", loc.Get("nav.section.network"));
        if (adv && report.Health is not null) AppendNavLink(sb, "findings", loc.Get("nav.section.findings"));
        if (adv && report.Health is not null) AppendNavLink(sb, "recommendations", loc.Get("nav.section.recommendations"));
        AppendNavLink(sb, "software", loc.Get("nav.section.software"));
        sb.AppendLine("    </div>");
        sb.AppendLine("  </nav>");
        sb.AppendLine("</header>");

        sb.AppendLine("<main class=\"container\">");
        sb.AppendLine($"  <div class=\"readonly-banner\">{e(loc.Get("common.readOnlyNotice"))}</div>");

        // 1. OVERVIEW
        AppendOverviewSection(sb, report, loc, adv);

        // 2. DEVICE
        AppendDeviceSection(sb, report, loc);

        // 3. OPERATING SYSTEM
        AppendOsSection(sb, report, loc);

        // 4. HARDWARE
        AppendHardwareSection(sb, report, loc);

        // 5. CONNECTED PERIPHERALS (Advanced)
        if (adv)
        {
            AppendPeripheralsSection(sb, report.Peripherals ?? new PeripheralInventoryData(), loc);
        }

        // 6. HEALTH STATUS & 30-DAY DIAGNOSTICS (Advanced)
        if (adv && report.Health is not null)
        {
            AppendHealthSection(sb, report, loc);
        }
        if (adv && report.Telemetry is not null)
        {
            AppendDiagnosticsSection(sb, report, loc);
        }

        // 7. SECURITY
        AppendSecuritySection(sb, report, loc);

        // 8. NETWORK
        AppendNetworkSection(sb, report, loc);

        // 9. FINDINGS & 10. RECOMMENDATIONS (Advanced — kept ahead of software appendix for executive readability)
        if (adv && report.Health is not null)
        {
            AppendFindingsSection(sb, report.Health, loc);
            AppendRecommendationsSection(sb, report.Health, loc);
        }

        // 11. INSTALLED SOFTWARE (appendix; says so when the option was off)
        AppendInstalledSoftwareSection(sb, report, loc);

        // Warnings & Standards Disclaimer Footer
        AppendWarningsAndFooter(sb, report, loc);

        sb.AppendLine("</main>");
        sb.Append("<script>");
        sb.Append(scriptBody);
        sb.AppendLine("</script>");
        sb.AppendLine("</body>");
        sb.AppendLine("</html>");
        return sb.ToString();
    }

    private static void AppendNavLink(StringBuilder sb, string id, string label, bool active = false)
    {
        string cls = active ? "nav-link active" : "nav-link";
        sb.AppendLine($"      <a href=\"#{id}\" class=\"{cls}\" data-section=\"{id}\">{SafeTextEncoder.HtmlEncode(label)}</a>");
    }

    private static void AppendOverviewSection(StringBuilder sb, FullDeviceReport report, ILocalizer loc, bool adv)
    {
        CoreInventoryData c = report.Core;
        string e(string? v) => SafeTextEncoder.HtmlEncode(string.IsNullOrWhiteSpace(v) ? loc.Get("common.unavailable") : v);

        string cpuSub = loc.LanguageCode == "tr-TR"
            ? $"{c.CpuCores} Çekirdek / {c.CpuLogicalProcessors} İş Parçacığı"
            : $"{c.CpuCores} Cores / {c.CpuLogicalProcessors} Threads";

        string diskCountSub = loc.LanguageCode == "tr-TR"
            ? $"{c.PhysicalDisks.Count} fiziksel disk"
            : $"{c.PhysicalDisks.Count} physical disk(s)";

        sb.AppendLine("<section id=\"overview\" class=\"section\">");
        sb.AppendLine($"  <h2 class=\"section-title\">{e(loc.Get("nav.section.overview"))}</h2>");

        // Top KPI Row
        sb.AppendLine("  <div class=\"kpi-grid\">");
        AppendKpiCard(sb, loc.Get("field.computerName"), c.ComputerName, c.DeviceType);
        AppendKpiCard(sb, loc.Get("field.manufacturerModel"), c.ManufacturerModel, $"{loc.Get("field.serialNumber")}: {(string.IsNullOrWhiteSpace(c.SerialNumber) ? loc.Get("common.unverified") : c.SerialNumber)}");
        AppendKpiCard(sb, loc.Get("field.activeUser"), c.ActiveUser, report.IsAdministrator ? loc.Get("home.privilegeAdmin") : loc.Get("home.privilegeStandard"));
        AppendKpiCard(sb, loc.Get("report.generatedAt"), report.GeneratedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), adv ? loc.Get("mode.advanced.title") : loc.Get("mode.standard.title"));
        AppendKpiCard(sb, loc.Get("field.os"), c.OsCaption, $"{c.OsDisplayVersion} (Build {c.OsBuildNumber})");
        AppendKpiCard(sb, loc.Get("field.cpu"), c.CpuName, cpuSub);
        AppendKpiCard(sb, loc.Get("field.ramTotal"), c.RamTotalSummary, c.FreeRamGb.HasValue ? $"{loc.Get("health.ramFree")}: {c.FreeRamGb:0.#} GB" : string.Empty);
        AppendKpiCard(sb, loc.Get("field.systemDrive"), c.SystemDriveSummary, diskCountSub);

        if (adv && report.Health is not null)
        {
            bool insufficient = !report.Health.HasMeasuredScore ||
                report.Health.StatusCategoryKey.Equals("insufficient", StringComparison.OrdinalIgnoreCase);
            string scoreColor = insufficient ? "#64748B" : GetScoreColor(report.Health.OverallScore);
            string scoreDisplay = insufficient ? "—" : $"{report.Health.OverallScore} / 100";
            sb.AppendLine("    <div class=\"kpi-card kpi-highlight\">");
            sb.AppendLine($"      <div class=\"kpi-label\">{e(loc.Get("overview.healthScore"))}</div>");
            sb.AppendLine($"      <div class=\"kpi-value\" style=\"color:{scoreColor}\">{scoreDisplay}</div>");
            sb.AppendLine($"      <div class=\"kpi-sub\">{e(report.Health.ScoreBandLabel)} · {e(loc.Get("health.dataCoverage"))}: {report.Health.DataCoveragePercent}%</div>");
            sb.AppendLine("    </div>");

            string critColor = report.Health.CriticalCount > 0 ? "#DC2626" : "#16A34A";
            sb.AppendLine("    <div class=\"kpi-card\">");
            sb.AppendLine($"      <div class=\"kpi-label\">{e(loc.Get("overview.criticalFindings"))}</div>");
            sb.AppendLine($"      <div class=\"kpi-value\" style=\"color:{critColor}\">{report.Health.CriticalCount}</div>");
            sb.AppendLine($"      <div class=\"kpi-sub\">{e(loc.Get("overview.highFindings"))}: {report.Health.HighCount} · {e(report.Health.DataCoverageSummary)}</div>");
            sb.AppendLine("    </div>");
        }

        string secLabel = ResolveOverallSecurityPosture(report, loc, out string secColor);
        sb.AppendLine("    <div class=\"kpi-card\">");
        sb.AppendLine($"      <div class=\"kpi-label\">{e(loc.Get("overview.securityStatus"))}</div>");
        sb.AppendLine($"      <div class=\"kpi-value\" style=\"color:{secColor}\">{e(secLabel)}</div>");
        sb.AppendLine($"      <div class=\"kpi-sub\">BitLocker: {e(c.Security.BitLockerText)} · TPM: {e(c.Security.TpmText)}</div>");
        sb.AppendLine("    </div>");

        sb.AppendLine("  </div>");
        sb.AppendLine("</section>");
    }

    private static void AppendKpiCard(StringBuilder sb, string label, string value, string sub)
    {
        sb.AppendLine("    <div class=\"kpi-card\">");
        sb.AppendLine($"      <div class=\"kpi-label\">{SafeTextEncoder.HtmlEncode(label)}</div>");
        sb.AppendLine($"      <div class=\"kpi-value\">{SafeTextEncoder.HtmlEncode(string.IsNullOrWhiteSpace(value) ? "-" : value)}</div>");
        if (!string.IsNullOrWhiteSpace(sub))
        {
            sb.AppendLine($"      <div class=\"kpi-sub\">{SafeTextEncoder.HtmlEncode(sub)}</div>");
        }
        sb.AppendLine("    </div>");
    }

    private static void AppendDeviceSection(StringBuilder sb, FullDeviceReport report, ILocalizer loc)
    {
        CoreInventoryData c = report.Core;
        sb.AppendLine("<section id=\"device\" class=\"section\">");
        sb.AppendLine($"  <h2 class=\"section-title\">{SafeTextEncoder.HtmlEncode(loc.Get("nav.section.device"))}</h2>");
        string serialDisplay = string.IsNullOrWhiteSpace(c.SerialNumber)
            ? FormatSerialStatusFallback(c.SerialVerification, loc)
            : (c.SerialVerification is { Sources.Count: > 0 } sv && !string.IsNullOrWhiteSpace(sv.PrimarySource)
                ? $"{c.SerialNumber} [{FormatSerialStatusBadge(sv.Status, loc)} · {sv.PrimarySource}]"
                : c.SerialNumber);

        var rows = new List<(string Key, string Value, DataReliability? Rel)>
        {
            (loc.Get("field.deviceType"), c.DeviceType, DataReliability.Verified),
            (loc.Get("field.hardwareBuildType"), c.HardwareBuildType, string.IsNullOrWhiteSpace(c.HardwareBuildType) ? null : DataReliability.Verified),
            (loc.Get("field.computerName"), c.ComputerName, DataReliability.Verified),
            (loc.Get("field.activeUser"), c.ActiveUser, DataReliability.Verified),
            (loc.Get("field.manufacturerModel"), c.ManufacturerModel, GetRel(c, "manufacturerModel")),
            (loc.Get("field.serialNumber"), serialDisplay, GetRel(c, "serialNumber")),
            (loc.Get("field.systemUuid"), c.SystemUuid, GetRel(c, "systemUuid")),
            (loc.Get("field.motherboard"), c.Motherboard, GetRel(c, "motherboard")),
            (loc.Get("field.bios"), c.BiosSummary, GetRel(c, "bios"))
        };
        if (c.SerialVerification is { Status: SerialVerificationStatus.Conflicting } svConflict &&
            !string.IsNullOrWhiteSpace(svConflict.ConflictSummary))
        {
            rows.Add((loc.Get("serial.conflictDetail"), svConflict.ConflictSummary, DataReliability.Conflicting));
        }
        foreach ((string hk, string hv) in BuildHandoverRows(report.Handover, loc))
        {
            rows.Add((hk, hv, DataReliability.Verified));
        }

        AppendVerifiedKvTable(sb, rows, loc);
        sb.AppendLine("</section>");
    }

    private static void AppendOsSection(StringBuilder sb, FullDeviceReport report, ILocalizer loc)
    {
        CoreInventoryData c = report.Core;
        sb.AppendLine("<section id=\"os\" class=\"section\">");
        sb.AppendLine($"  <h2 class=\"section-title\">{SafeTextEncoder.HtmlEncode(loc.Get("nav.section.os"))}</h2>");
        var rows = new List<(string, string)>
        {
            (loc.Get("field.os"), c.OsSummary),
            (loc.Get("field.license"), c.Security.LicenseText),
            (loc.Get("field.joinStatus"), c.Security.JoinStatusText),
            (loc.Get("field.osInstallDate"), c.OsInstallDate),
            (loc.Get("field.lastBoot"), c.LastBootText),
            (loc.Get("field.uptime"), c.UptimeText)
        };
        if (report.Telemetry is not null)
        {
            rows.Add((loc.Get("security.windowsUpdate"), report.Telemetry.WindowsUpdateSummaryText));
            rows.Add((loc.Get("health.pendingReboot"), report.Telemetry.PendingReboot
                ? $"{loc.Get("common.yes")} ({string.Join(", ", report.Telemetry.PendingRebootReasons)})"
                : loc.Get("common.no")));
        }

        AppendKvTable(sb, rows, loc);
        sb.AppendLine("</section>");
    }

    private static void AppendHardwareSection(StringBuilder sb, FullDeviceReport report, ILocalizer loc)
    {
        CoreInventoryData c = report.Core;
        sb.AppendLine("<section id=\"hardware\" class=\"section\">");
        sb.AppendLine($"  <h2 class=\"section-title\">{SafeTextEncoder.HtmlEncode(loc.Get("nav.section.hardware"))}</h2>");
        var hwSummaryRows = new List<(string, string)>
        {
            (loc.Get("field.cpu"), c.CpuSummary),
            (loc.Get("field.ramTotal"), c.RamTotalSummary),
            (loc.Get("field.ramModules"), c.RamModulesSummary),
            (loc.Get("field.monitors"), c.MonitorsSummary),
            (loc.Get("field.resolution"), c.ResolutionSummary),
            (loc.Get("field.battery"), c.BatterySummary)
        };
        // Avoid duplicating GPU/Storage rows when structured detail tables render directly below
        if (c.Gpus.Count == 0) hwSummaryRows.Add((loc.Get("field.gpu"), c.GpuSummary));
        if (c.PhysicalDisks.Count == 0) hwSummaryRows.Add((loc.Get("field.storage"), c.StorageSummary));
        if (c.LogicalDisks.Count == 0) hwSummaryRows.Add((loc.Get("field.systemDrive"), c.SystemDriveSummary));
        AppendKvTable(sb, hwSummaryRows, loc);

        // GPU detail table
        if (c.Gpus.Count > 0)
        {
            sb.AppendLine($"  <h3 class=\"sub-title\">{SafeTextEncoder.HtmlEncode(loc.Get("hw.gpusTitle"))} ({c.Gpus.Count})</h3>");
            sb.AppendLine("  <div class=\"table-wrap\"><table class=\"data-table sortable\"><thead><tr>");
            foreach (string h in new[] {
                loc.Get("hw.col.model"), loc.Get("hw.col.vram"), loc.Get("hw.col.driver"),
                loc.Get("hw.col.temp"), loc.Get("hw.col.utilization"), loc.Get("reliability.label") })
            {
                sb.AppendLine($"    <th>{SafeTextEncoder.HtmlEncode(h)}</th>");
            }
            sb.AppendLine("  </tr></thead><tbody>");
            foreach (GpuInfo gpu in c.Gpus)
            {
                string vram = gpu.VramGb.HasValue ? $"{gpu.VramGb:0.#} GB" : loc.Get("common.unavailable");
                string drv = string.IsNullOrWhiteSpace(gpu.DriverVersion) ? loc.Get("common.unavailable") : gpu.DriverVersion;
                if (!string.IsNullOrWhiteSpace(gpu.WddmDriverVersion) && !gpu.WddmDriverVersion.Equals(gpu.DriverVersion, StringComparison.OrdinalIgnoreCase))
                {
                    drv += $" (WDDM {gpu.WddmDriverVersion})";
                }
                string temp = gpu.TemperatureC is > 0 ? $"{gpu.TemperatureC} °C" : loc.Get("common.unavailable");
                string util = gpu.UtilizationPercent.HasValue ? $"{gpu.UtilizationPercent}%" : loc.Get("common.unavailable");

                sb.AppendLine("  <tr>");
                sb.AppendLine($"    <td><strong>{SafeTextEncoder.HtmlEncode(gpu.Name)}</strong></td>");
                sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(vram)}</td>");
                sb.AppendLine($"    <td><code>{SafeTextEncoder.HtmlEncode(drv)}</code></td>");
                sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(temp)}</td>");
                sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(util)}</td>");
                sb.AppendLine($"    <td>{RenderReliabilityPill(gpu.Reliability, loc)}</td>");
                sb.AppendLine("  </tr>");
            }
            sb.AppendLine("  </tbody></table></div>");
        }

        // Physical Disks + SMART Telemetry table (omit SMART column in Standard mode where telemetry is intentionally not queried)
        if (c.PhysicalDisks.Count > 0)
        {
            bool showSmart = report.Telemetry is not null;
            sb.AppendLine($"  <h3 class=\"sub-title\">{SafeTextEncoder.HtmlEncode(loc.Get("hw.disksTitle"))} ({c.PhysicalDisks.Count})</h3>");
            sb.AppendLine("  <div class=\"table-wrap\"><table class=\"data-table sortable\"><thead><tr>");
            var diskHeaders = new List<string>
            {
                loc.Get("hw.col.model"), loc.Get("hw.col.manufacturer"), loc.Get("hw.col.type"),
                loc.Get("hw.col.capacity"), loc.Get("hw.col.serial"), loc.Get("hw.col.storageHealth")
            };
            if (showSmart) diskHeaders.Add(loc.Get("hw.col.smartStatus"));
            foreach (string h in diskHeaders)
            {
                sb.AppendLine($"    <th>{SafeTextEncoder.HtmlEncode(h)}</th>");
            }
            sb.AppendLine("  </tr></thead><tbody>");
            for (int i = 0; i < c.PhysicalDisks.Count; i++)
            {
                PhysicalDiskInfo disk = c.PhysicalDisks[i];
                string localizedDiskHealth = LocalizeDiskHealth(disk.HealthStatus, loc);
                string sysBadge = disk.IsSystemDisk ? " <span class=\"pill pill-info\">C:</span>" : string.Empty;
                sb.AppendLine("  <tr>");
                sb.AppendLine($"    <td><strong>{SafeTextEncoder.HtmlEncode(disk.Model)}</strong>{sysBadge}</td>");
                sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(string.IsNullOrWhiteSpace(disk.Manufacturer) ? loc.Get("common.unverified") : disk.Manufacturer)}</td>");
                sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode($"{disk.MediaType} / {disk.BusType}")}</td>");
                sb.AppendLine($"    <td class=\"nowrap\">{disk.SizeGb:0.#} GB</td>");
                sb.AppendLine($"    <td>{RenderCodeOrDash(disk.SerialNumber, allowWrap: disk.SerialNumber.Length > 18)}</td>");
                sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(localizedDiskHealth)}</td>");
                if (showSmart)
                {
                    // Prefer 1-to-1 positional index (matches WindowsHealthTelemetryCollector & PdfReportGenerator) so identical-model disks never hide a 2nd disk's fault
                    DiskHealthTelemetry? dt = (i < report.Telemetry!.DiskHealth.Count ? report.Telemetry.DiskHealth[i] : null)
                        ?? report.Telemetry.DiskHealth.FirstOrDefault(x => x.Model.Equals(disk.Model, StringComparison.OrdinalIgnoreCase));

                    string smartTxt = dt is not null && !string.IsNullOrWhiteSpace(dt.SmartStatusText)
                        ? dt.SmartStatusText
                        : loc.Get("common.smartUnavailable");
                    if (dt?.TemperatureC is > 0) smartTxt += $" · {dt.TemperatureC} °C";
                    if (dt?.WearPercent is >= 0) smartTxt += $" · {loc.Format("common.diskWear", dt.WearPercent.Value)}";

                    sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(smartTxt)} {(dt is not null ? RenderReliabilityPill(dt.SmartReliability, loc) : string.Empty)}</td>");
                }
                sb.AppendLine("  </tr>");
            }
            sb.AppendLine("  </tbody></table></div>");
        }

        // Fixed Disk Volumes table
        if (c.LogicalDisks.Count > 0)
        {
            sb.AppendLine($"  <h3 class=\"sub-title\">{SafeTextEncoder.HtmlEncode(loc.Get("hw.volumesTitle"))} ({c.LogicalDisks.Count})</h3>");
            sb.AppendLine("  <div class=\"table-wrap\"><table class=\"data-table sortable\"><thead><tr>");
            foreach (string h in new[] {
                loc.Get("hw.col.drive"), loc.Get("hw.col.label"), loc.Get("hw.col.fileSystem"),
                loc.Get("hw.col.capacity"), loc.Get("hw.col.freeSpace") })
            {
                sb.AppendLine($"    <th>{SafeTextEncoder.HtmlEncode(h)}</th>");
            }
            sb.AppendLine("  </tr></thead><tbody>");
            foreach (LogicalDiskInfo vol in c.LogicalDisks)
            {
                string freeFmt = loc.LanguageCode == "tr-TR"
                    ? $"{vol.FreeGb:0.#} GB (%{vol.FreePercent:0.#})"
                    : $"{vol.FreeGb:0.#} GB ({vol.FreePercent:0.#}%)";
                sb.AppendLine("  <tr>");
                sb.AppendLine($"    <td><strong><code>{SafeTextEncoder.HtmlEncode(vol.DriveLetter)}</code></strong></td>");
                sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(string.IsNullOrWhiteSpace(vol.VolumeName) ? "-" : vol.VolumeName)}</td>");
                sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(vol.FileSystem)}</td>");
                sb.AppendLine($"    <td>{vol.TotalGb:0.#} GB</td>");
                sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(freeFmt)}</td>");
                sb.AppendLine("  </tr>");
            }
            sb.AppendLine("  </tbody></table></div>");
        }

        sb.AppendLine("</section>");
    }

    private static void AppendPeripheralsSection(StringBuilder sb, PeripheralInventoryData periph, ILocalizer loc)
    {
        sb.AppendLine("<section id=\"peripherals\" class=\"section\">");
        sb.AppendLine($"  <h2 class=\"section-title\">{SafeTextEncoder.HtmlEncode(loc.Get("nav.section.peripherals"))}</h2>");

        // Monitors Table
        sb.AppendLine($"  <h3 class=\"sub-title\">{SafeTextEncoder.HtmlEncode(loc.Get("periph.monitors"))} ({periph.Monitors.Count})</h3>");
        if (periph.Monitors.Count == 0)
        {
            sb.AppendLine($"  <p class=\"muted\">{SafeTextEncoder.HtmlEncode(loc.Get("periph.empty"))}</p>");
        }
        else
        {
            sb.AppendLine("  <div class=\"table-wrap\"><table class=\"data-table sortable\"><thead><tr>");
            foreach (string h in new[] {
                loc.Get("periph.col.screenType"), loc.Get("periph.col.manufacturer"), loc.Get("periph.col.model"),
                loc.Get("periph.col.serial"), loc.Get("periph.col.size"), loc.Get("periph.col.resolution"),
                loc.Get("periph.col.refreshRate"), loc.Get("periph.col.connection"), loc.Get("reliability.label") })
            {
                sb.AppendLine($"    <th>{SafeTextEncoder.HtmlEncode(h)}</th>");
            }
            sb.AppendLine("  </tr></thead><tbody>");
            foreach (MonitorDetail m in periph.Monitors)
            {
                string typeBadge = m.IsInternal
                    ? $"<span class=\"pill pill-info\">{SafeTextEncoder.HtmlEncode(loc.Get("common.internal"))}</span>"
                    : $"<span class=\"pill pill-ok\">{SafeTextEncoder.HtmlEncode(loc.Get("common.external"))}</span>";
                sb.AppendLine("  <tr>");
                sb.AppendLine($"    <td>{typeBadge}</td>");
                sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(m.Manufacturer)}</td>");
                sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(m.Model)}</td>");
                sb.AppendLine($"    <td>{RenderCodeOrDash(m.SerialNumber, allowWrap: m.SerialNumber.Length > 18)}</td>");
                sb.AppendLine($"    <td class=\"nowrap\">{SafeTextEncoder.HtmlEncode(m.ScreenSizeInches)}</td>");
                sb.AppendLine($"    <td class=\"nowrap\">{SafeTextEncoder.HtmlEncode(m.Resolution)}</td>");
                sb.AppendLine($"    <td class=\"nowrap\">{SafeTextEncoder.HtmlEncode(m.RefreshRateHz)}</td>");
                sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(m.ConnectionType)}</td>");
                sb.AppendLine($"    <td>{RenderReliabilityPill(m.Reliability, loc)}</td>");
                sb.AppendLine("  </tr>");
            }
            sb.AppendLine("  </tbody></table></div>");
        }

        AppendPeripheralCategoryTable(sb, loc.Get("periph.powerDock"), periph.PowerAndDocks, loc);
        AppendPeripheralCategoryTable(sb, loc.Get("periph.keyboards"), periph.Keyboards, loc);
        AppendPeripheralCategoryTable(sb, loc.Get("periph.mice"), periph.Mice, loc);
        AppendPeripheralCategoryTable(sb, loc.Get("periph.others"), periph.OtherPeripherals, loc);
        if (periph.DisconnectedRegistered.Count > 0)
        {
            AppendPeripheralCategoryTable(sb, loc.Get("periph.disconnected"), periph.DisconnectedRegistered, loc);
        }

        sb.AppendLine("</section>");
    }

    private static void AppendPeripheralCategoryTable(StringBuilder sb, string heading, List<PeripheralDevice> items, ILocalizer loc)
    {
        sb.AppendLine($"  <h3 class=\"sub-title\">{SafeTextEncoder.HtmlEncode(heading)} ({items.Count})</h3>");
        if (items.Count == 0)
        {
            sb.AppendLine($"  <p class=\"muted\">{SafeTextEncoder.HtmlEncode(loc.Get("periph.empty"))}</p>");
            return;
        }

        sb.AppendLine("  <div class=\"table-wrap\"><table class=\"data-table sortable\"><thead><tr>");
        foreach (string h in new[] {
            loc.Get("periph.col.category"), loc.Get("periph.col.manufacturer"), loc.Get("periph.col.model"),
            loc.Get("periph.col.serial"), loc.Get("periph.col.connection"), loc.Get("periph.col.status"),
            loc.Get("reliability.label") })
        {
            sb.AppendLine($"    <th>{SafeTextEncoder.HtmlEncode(h)}</th>");
        }
        sb.AppendLine("  </tr></thead><tbody>");
        foreach (PeripheralDevice d in items)
        {
            string stPill = d.IsConnected
                ? $"<span class=\"pill pill-ok\">{SafeTextEncoder.HtmlEncode(d.Status)}</span>"
                : $"<span class=\"pill pill-muted\">{SafeTextEncoder.HtmlEncode(d.Status)}</span>";
            sb.AppendLine("  <tr>");
            sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(d.Category)}</td>");
            sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(d.Manufacturer)}</td>");
            sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(d.Model)}</td>");
            sb.AppendLine($"    <td><code>{SafeTextEncoder.HtmlEncode(d.SerialNumber)}</code></td>");
            sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(d.ConnectionType)}</td>");
            sb.AppendLine($"    <td>{stPill}</td>");
            sb.AppendLine($"    <td>{RenderReliabilityPill(d.Reliability, loc)}</td>");
            sb.AppendLine("  </tr>");
        }
        sb.AppendLine("  </tbody></table></div>");
    }

    private static void AppendHealthSection(StringBuilder sb, FullDeviceReport report, ILocalizer loc)
    {
        HealthAnalysisResult h = report.Health!;
        bool insufficient = !h.HasMeasuredScore ||
            h.StatusCategoryKey.Equals("insufficient", StringComparison.OrdinalIgnoreCase);
        string color = insufficient ? "#64748B" : GetScoreColor(h.OverallScore);
        double dashOffset = insufficient ? 283.0 : 283.0 * (1.0 - (h.OverallScore / 100.0));
        string gaugeNum = insufficient ? "—" : h.OverallScore.ToString(CultureInfo.InvariantCulture);
        string gaugeAria = insufficient ? h.StatusCategoryLabel : $"{h.OverallScore}/100";

        sb.AppendLine("<section id=\"health\" class=\"section\">");
        sb.AppendLine($"  <h2 class=\"section-title\">{SafeTextEncoder.HtmlEncode(loc.Get("nav.section.health"))}</h2>");
        sb.AppendLine("  <div class=\"health-grid\">");

        // SVG Gauge Card
        sb.AppendLine("    <div class=\"card gauge-card\">");
        sb.AppendLine($"      <h3>{SafeTextEncoder.HtmlEncode(loc.Get("health.overallScore"))}</h3>");
        sb.AppendLine($"      <svg viewBox=\"0 0 120 120\" class=\"gauge-svg\" role=\"img\" aria-label=\"{SafeTextEncoder.HtmlEncode(gaugeAria)}\">");
        sb.AppendLine("        <circle cx=\"60\" cy=\"60\" r=\"45\" fill=\"none\" stroke=\"#E2E8F0\" stroke-width=\"10\"/>");
        sb.AppendLine($"        <circle cx=\"60\" cy=\"60\" r=\"45\" fill=\"none\" stroke=\"{color}\" stroke-width=\"10\" stroke-linecap=\"round\" stroke-dasharray=\"283\" stroke-dashoffset=\"{dashOffset.ToString("0.#", CultureInfo.InvariantCulture)}\" transform=\"rotate(-90 60 60)\"/>");
        sb.AppendLine($"        <text x=\"60\" y=\"58\" text-anchor=\"middle\" font-size=\"24\" font-weight=\"700\" fill=\"{color}\">{gaugeNum}</text>");
        sb.AppendLine($"        <text x=\"60\" y=\"76\" text-anchor=\"middle\" font-size=\"10\" fill=\"#475569\">{SafeTextEncoder.HtmlEncode(h.ScoreBandLabel)}</text>");
        sb.AppendLine("      </svg>");
        if (!string.IsNullOrWhiteSpace(h.StatusCategoryLabel))
        {
            string catPillCls = h.StatusCategoryKey switch
            {
                "good" => "pill-ok",
                "attention" => "pill-warn",
                "critical" => "pill-err",
                _ => "pill-muted"
            };
            sb.AppendLine($"      <div style=\"margin-top:8px\"><span class=\"pill {catPillCls}\">{SafeTextEncoder.HtmlEncode(h.StatusCategoryLabel)}</span></div>");
        }
        sb.AppendLine($"      <div class=\"muted\" style=\"font-size:11px;margin-top:6px\">{SafeTextEncoder.HtmlEncode(loc.Get("health.dataCoverage"))}: {SafeTextEncoder.HtmlEncode(h.DataCoverageSummary)}</div>");
        sb.AppendLine("    </div>");

        // Category Bars Card
        sb.AppendLine("    <div class=\"card\">");
        sb.AppendLine($"      <h3>{SafeTextEncoder.HtmlEncode(loc.Get("health.categoryScores"))}</h3>");
        foreach (CategoryScore cat in h.Categories)
        {
            string barColor = cat.Score.HasValue ? GetScoreColor(cat.Score.Value) : "#94A3B8";
            int width = cat.Score ?? 0;
            sb.AppendLine("      <div class=\"bar-row\">");
            sb.AppendLine($"        <div class=\"bar-meta\"><span>{SafeTextEncoder.HtmlEncode(cat.DisplayName)} ({SafeTextEncoder.HtmlEncode(loc.Get("health.weight"))}: {cat.Weight})</span><strong>{SafeTextEncoder.HtmlEncode(cat.Summary)}</strong></div>");
            sb.AppendLine($"        <div class=\"bar-track\"><div class=\"bar-fill\" style=\"width:{width}%;background:{barColor}\"></div></div>");
            sb.AppendLine("      </div>");
        }
        sb.AppendLine("    </div>");
        sb.AppendLine("  </div>");

        // Impact Factors
        sb.AppendLine("  <div class=\"card\" style=\"margin-top:16px\">");
        sb.AppendLine($"    <h3>{SafeTextEncoder.HtmlEncode(loc.Get("health.factors"))}</h3>");
        if (h.ImpactFactors.Count == 0)
        {
            sb.AppendLine($"    <p class=\"muted\">{SafeTextEncoder.HtmlEncode(loc.Get("health.noFactors"))}</p>");
        }
        else
        {
            sb.AppendLine("    <ul class=\"factor-list\">");
            foreach (string f in h.ImpactFactors)
            {
                sb.AppendLine($"      <li>{SafeTextEncoder.HtmlEncode(f)}</li>");
            }
            sb.AppendLine("    </ul>");
        }
        sb.AppendLine("  </div>");
        sb.AppendLine("</section>");
    }

    private static void AppendDiagnosticsSection(StringBuilder sb, FullDeviceReport report, ILocalizer loc)
    {
        HealthTelemetryData t = report.Telemetry!;
        CrashDumpSummary cd = t.CrashDumps;
        WindowsUpdateStatusInfo wu = t.WindowsUpdateStatus;
        PendingRebootDetail pr = t.PendingRebootInfo;

        string FmtCount(int? v) => v.HasValue ? v.Value.ToString(CultureInfo.InvariantCulture) : loc.Get("diag.undetected");

        sb.AppendLine("<section id=\"diagnostics\" class=\"section\">");
        sb.AppendLine($"  <h2 class=\"section-title\">{SafeTextEncoder.HtmlEncode(loc.Get("diag.sectionTitle"))}</h2>");

        // 4 KPI Cards for 30-day diagnostics
        sb.AppendLine("  <div class=\"kpi-grid\" style=\"margin-bottom:14px\">");
        sb.AppendLine($"    <div class=\"kpi-card\"><div class=\"kpi-label\">{SafeTextEncoder.HtmlEncode(loc.Get("diag.kpi.critical"))}</div><div class=\"kpi-value\">{SafeTextEncoder.HtmlEncode(FmtCount(t.CriticalEventCount30d))}</div><div class=\"kpi-sub\">{SafeTextEncoder.HtmlEncode(loc.Format("diag.windowDays", t.EventLogWindowDays))}</div></div>");
        sb.AppendLine($"    <div class=\"kpi-card\"><div class=\"kpi-label\">{SafeTextEncoder.HtmlEncode(loc.Get("diag.kpi.shutdowns"))}</div><div class=\"kpi-value\">{SafeTextEncoder.HtmlEncode(FmtCount(t.KernelPowerOrBugCheckCount))}</div><div class=\"kpi-sub\">{SafeTextEncoder.HtmlEncode(loc.Get("diag.bsodEvents"))}: {SafeTextEncoder.HtmlEncode(FmtCount(t.BsodEventCount))}</div></div>");
        sb.AppendLine($"    <div class=\"kpi-card\"><div class=\"kpi-label\">{SafeTextEncoder.HtmlEncode(loc.Get("diag.kpi.storage"))}</div><div class=\"kpi-value\">{SafeTextEncoder.HtmlEncode(FmtCount(t.DiskErrorEventCount))}</div><div class=\"kpi-sub\">{SafeTextEncoder.HtmlEncode(loc.Get("diag.wheaEvents"))}: {SafeTextEncoder.HtmlEncode(FmtCount(t.WheaErrorEventCount))}</div></div>");
        sb.AppendLine($"    <div class=\"kpi-card\"><div class=\"kpi-label\">{SafeTextEncoder.HtmlEncode(loc.Get("diag.kpi.services"))}</div><div class=\"kpi-value\">{SafeTextEncoder.HtmlEncode(FmtCount(t.ServiceCrashEventCount))}</div><div class=\"kpi-sub\">{SafeTextEncoder.HtmlEncode(loc.Get("diag.displayResets"))}: {SafeTextEncoder.HtmlEncode(FmtCount(t.DisplayDriverResetCount))}</div></div>");
        sb.AppendLine("  </div>");

        // BSOD/Minidump, Windows Update & Pending Reboot KV summary
        string dumpSummary = !cd.MinidumpFolderAccessible
            ? loc.Get("diag.dumpAccessDenied")
            : (cd.TotalDumpCount == 0 && !cd.HasMemoryDmp
                ? loc.Get("diag.dumpNone")
                : loc.Format("diag.dumpCountSummary", cd.TotalDumpCount, cd.Last30DaysDumpCount)
                  + (cd.LatestDumpTime.HasValue ? $" · {loc.Get("diag.latest")}: {cd.LatestDumpTime.Value.ToLocalTime():yyyy-MM-dd HH:mm}" : string.Empty)
                  + (cd.HasMemoryDmp ? $" · MEMORY.DMP ({cd.MemoryDmpSizeMb:0.#} MB)" : string.Empty));

        string pendingUpdText = wu.PendingUpdatesReliability == DataReliability.Verified && wu.PendingUpdateCount.HasValue
            ? (wu.PendingUpdateCount.Value == 0 ? loc.Get("diag.wuNonePending") : loc.Format("diag.wuPendingCount", wu.PendingUpdateCount.Value))
            : loc.Get("diag.undetected");

        string wuLastText = wu.LastSuccessfulUpdateDate.HasValue
            ? $"{wu.LastSuccessfulUpdateDate.Value.ToLocalTime():yyyy-MM-dd}" + (string.IsNullOrWhiteSpace(wu.LastSuccessfulUpdateTitle) ? string.Empty : $" ({wu.LastSuccessfulUpdateTitle})")
            : (string.IsNullOrWhiteSpace(t.WindowsUpdateSummaryText) ? loc.Get("diag.undetected") : t.WindowsUpdateSummaryText);

        string wuDeltaText = wu.DaysBetweenCheckAndInstall.HasValue
            ? loc.Format("diag.wuCheckInstallDelta", wu.DaysBetweenCheckAndInstall.Value)
            : loc.Get("diag.undetected");

        string rebootText = pr.IsRebootPending
            ? $"{loc.Get("common.yes")} ({string.Join(", ", pr.Reasons)})"
            : loc.Get("common.no");
        if (pr.PendingFileRenameCount > 0)
        {
            rebootText += $" · PendingFileRenameOperations: {pr.PendingFileRenameCount}";
        }

        AppendKvTable(sb,
        [
            (loc.Get("diag.bsodMinidump"), dumpSummary),
            (loc.Get("diag.wuLastSuccess"), wuLastText),
            (loc.Get("diag.wuCurrentBuild"), string.IsNullOrWhiteSpace(report.Core.OsBuildNumber) ? loc.Get("diag.undetected") : report.Core.OsBuildNumber),
            (loc.Get("diag.wuInstalledKbCount"), wu.TotalInstalledKbCount > 0 ? wu.TotalInstalledKbCount.ToString(CultureInfo.InvariantCulture) : loc.Get("diag.undetected")),
            (loc.Get("diag.wuPending"), pendingUpdText),
            (loc.Get("diag.wuCheckDelta"), wuDeltaText),
            (loc.Get("diag.pendingRebootDetail"), rebootText)
        ], loc);

        if (!string.IsNullOrWhiteSpace(cd.Note))
        {
            sb.AppendLine($"  <p class=\"muted\" style=\"font-size:12px;margin-top:8px\">{SafeTextEncoder.HtmlEncode(cd.Note)}</p>");
        }

        // Dump files table
        if (cd.DumpFiles.Count > 0)
        {
            sb.AppendLine($"  <h3 class=\"sub-title\">{SafeTextEncoder.HtmlEncode(loc.Get("diag.dumpTableTitle"))}</h3>");
            sb.AppendLine("  <div class=\"table-wrap\"><table class=\"data-table\"><thead><tr>");
            foreach (string h in new[] { loc.Get("diag.dump.col.file"), loc.Get("diag.dump.col.type"), loc.Get("diag.dump.col.date"), loc.Get("diag.dump.col.size"), loc.Get("diag.dump.col.last30"), loc.Get("diag.dump.col.status") })
                sb.AppendLine($"    <th>{SafeTextEncoder.HtmlEncode(h)}</th>");
            sb.AppendLine("  </tr></thead><tbody>");
            foreach (CrashDumpFileInfo d in cd.DumpFiles)
            {
                sb.AppendLine("  <tr>");
                sb.AppendLine($"    <td><code class=\"code-nowrap\">{SafeTextEncoder.HtmlEncode(d.FileName)}</code></td>");
                sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(d.Kind)}</td>");
                sb.AppendLine($"    <td class=\"nowrap\">{d.Timestamp.ToLocalTime():yyyy-MM-dd HH:mm}</td>");
                sb.AppendLine($"    <td class=\"nowrap\">{d.SizeMb:0.##} MB</td>");
                sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(d.WithinLast30Days ? loc.Get("common.yes") : loc.Get("common.no"))}</td>");
                sb.AppendLine($"    <td class=\"muted\">{SafeTextEncoder.HtmlEncode(d.AnalysisNote)}</td>");
                sb.AppendLine("  </tr>");
            }
            sb.AppendLine("  </tbody></table></div>");
        }

        // Recent Installed KBs
        if (wu.RecentInstalledUpdates.Count > 0)
        {
            sb.AppendLine($"  <h3 class=\"sub-title\">{SafeTextEncoder.HtmlEncode(loc.Get("diag.kbTableTitle"))}</h3>");
            sb.AppendLine("  <div class=\"table-wrap\"><table class=\"data-table\"><thead><tr>");
            sb.AppendLine($"    <th>{SafeTextEncoder.HtmlEncode(loc.Get("diag.kb.col.id"))}</th>");
            sb.AppendLine($"    <th>{SafeTextEncoder.HtmlEncode(loc.Get("diag.kb.col.desc"))}</th>");
            sb.AppendLine($"    <th>{SafeTextEncoder.HtmlEncode(loc.Get("diag.kb.col.date"))}</th>");
            sb.AppendLine("  </tr></thead><tbody>");
            foreach (InstalledUpdateInfo kb in wu.RecentInstalledUpdates.Take(10))
            {
                sb.AppendLine("  <tr>");
                sb.AppendLine($"    <td><code class=\"code-nowrap\">{SafeTextEncoder.HtmlEncode(kb.HotFixId)}</code></td>");
                sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(string.IsNullOrWhiteSpace(kb.Description) ? "—" : kb.Description)}</td>");
                sb.AppendLine($"    <td class=\"nowrap\">{SafeTextEncoder.HtmlEncode(string.IsNullOrWhiteSpace(kb.InstalledOn) ? "—" : kb.InstalledOn)}</td>");
                sb.AppendLine("  </tr>");
            }
            sb.AppendLine("  </tbody></table></div>");
        }

        // Recent Important 30-Day Events
        sb.AppendLine($"  <h3 class=\"sub-title\">{SafeTextEncoder.HtmlEncode(loc.Get("diag.eventsTableTitle"))} ({t.RecentImportantEvents.Count})</h3>");
        if (t.RecentImportantEvents.Count == 0)
        {
            sb.AppendLine($"  <p class=\"muted\">{SafeTextEncoder.HtmlEncode(loc.Get("diag.noImportantEvents"))}</p>");
        }
        else
        {
            sb.AppendLine("  <div class=\"table-wrap\"><table class=\"data-table sortable\"><thead><tr>");
            foreach (string h in new[] { loc.Get("diag.ev.col.time"), loc.Get("diag.ev.col.level"), loc.Get("diag.ev.col.category"), loc.Get("diag.ev.col.source"), loc.Get("diag.ev.col.summary") })
                sb.AppendLine($"    <th>{SafeTextEncoder.HtmlEncode(h)}</th>");
            sb.AppendLine("  </tr></thead><tbody>");
            foreach (SystemEventRecord ev in t.RecentImportantEvents)
            {
                string lvlCls = ev.Level.Equals(loc.Get("diag.level.critical"), StringComparison.OrdinalIgnoreCase) ? "sev-critical"
                    : (ev.Level.Equals(loc.Get("diag.level.error"), StringComparison.OrdinalIgnoreCase) ? "sev-high" : "sev-medium");
                sb.AppendLine("  <tr>");
                sb.AppendLine($"    <td class=\"nowrap\">{ev.Timestamp.ToLocalTime():yyyy-MM-dd HH:mm}</td>");
                sb.AppendLine($"    <td><span class=\"sev {lvlCls}\">{SafeTextEncoder.HtmlEncode(ev.Level)}</span></td>");
                sb.AppendLine($"    <td><strong>{SafeTextEncoder.HtmlEncode(ev.Category)}</strong></td>");
                sb.AppendLine($"    <td><code class=\"code-wrap\">{SafeTextEncoder.HtmlEncode(ev.Source)} (#{ev.EventId})</code></td>");
                sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(string.IsNullOrWhiteSpace(ev.MessageSummary) ? "—" : ev.MessageSummary)}</td>");
                sb.AppendLine("  </tr>");
            }
            sb.AppendLine("  </tbody></table></div>");
        }

        sb.AppendLine("</section>");
    }

    private static void AppendSecuritySection(StringBuilder sb, FullDeviceReport report, ILocalizer loc)
    {
        SecuritySummary s = report.Core.Security;
        HealthTelemetryData? t = report.Telemetry;

        sb.AppendLine("<section id=\"security\" class=\"section\">");
        sb.AppendLine($"  <h2 class=\"section-title\">{SafeTextEncoder.HtmlEncode(loc.Get("nav.section.security"))}</h2>");
        sb.AppendLine("  <div class=\"table-wrap\"><table class=\"data-table\"><thead><tr>");
        sb.AppendLine($"    <th>{SafeTextEncoder.HtmlEncode(loc.Get("security.control"))}</th>");
        sb.AppendLine($"    <th>{SafeTextEncoder.HtmlEncode(loc.Get("security.state"))}</th>");
        sb.AppendLine($"    <th>{SafeTextEncoder.HtmlEncode(loc.Get("reliability.label"))}</th>");
        sb.AppendLine($"    <th>{SafeTextEncoder.HtmlEncode(loc.Get("security.standard"))}</th>");
        sb.AppendLine("  </tr></thead><tbody>");

        var rows = new List<(string Control, string Value, DataReliability Rel, string Std)>
        {
            (loc.Get("field.secureBoot"), s.SecureBootText, s.SecureBootReliability, StandardsCatalog.MsBaseline),
            (loc.Get("field.tpm"), s.TpmText, s.TpmReliability, StandardsCatalog.CisControls),
            (loc.Get("field.bitlocker"), s.BitLockerText, s.BitLockerReliability, StandardsCatalog.Iso27001),
            (loc.Get("field.antivirus"), s.AntivirusText, s.AntivirusReliability, StandardsCatalog.CisControls),
            (loc.Get("field.joinStatus"), s.JoinStatusText, s.JoinStatusReliability, StandardsCatalog.Iso27001),
            (loc.Get("field.license"), s.LicenseText, s.LicenseReliability, StandardsCatalog.Iso19770)
        };

        if (t is not null)
        {
            rows.Add((loc.Get("security.defender"), t.DefenderStatusText, t.DefenderReliability, StandardsCatalog.MsBaseline));
            rows.Add((loc.Get("security.firewall"), t.FirewallSummaryText, t.FirewallReliability, StandardsCatalog.NistCsf));
            rows.Add((loc.Get("security.uac"), t.UacEnabled.HasValue ? (t.UacEnabled.Value ? loc.Get("common.enabled") : loc.Get("common.disabled")) : loc.Get("common.unavailable"), t.UacReliability, StandardsCatalog.MsBaseline));
            rows.Add((loc.Get("security.windowsUpdate"), t.WindowsUpdateSummaryText, t.WindowsUpdateReliability, StandardsCatalog.CisControls));
        }

        foreach ((string ctrl, string val, DataReliability rel, string std) in rows)
        {
            sb.AppendLine("  <tr>");
            sb.AppendLine($"    <td><strong>{SafeTextEncoder.HtmlEncode(ctrl)}</strong></td>");
            sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(string.IsNullOrWhiteSpace(val) ? loc.Get("common.unavailable") : val)}</td>");
            sb.AppendLine($"    <td>{RenderReliabilityPill(rel, loc)}</td>");
            sb.AppendLine($"    <td class=\"muted\">{SafeTextEncoder.HtmlEncode(std)}</td>");
            sb.AppendLine("  </tr>");
        }

        sb.AppendLine("  </tbody></table></div>");
        sb.AppendLine("</section>");
    }

    private static void AppendInstalledSoftwareSection(StringBuilder sb, FullDeviceReport report, ILocalizer loc)
    {
        List<InstalledSoftwareInfo> software = report.Core.InstalledSoftware;
        static string H(string? v) => SafeTextEncoder.HtmlEncode(v ?? string.Empty);
        static string PublisherKey(string? publisher) =>
            string.IsNullOrWhiteSpace(publisher) ? "__none__" : publisher.Trim().ToLowerInvariant();

        sb.AppendLine("<section id=\"software\" class=\"section\">");
        string countSuffix = report.HasSoftwareInventory ? $" ({software.Count})" : string.Empty;
        sb.AppendLine($"  <h2 class=\"section-title\">{H(loc.Get("nav.section.software"))}{countSuffix}</h2>");

        if (software.Count == 0)
        {
            sb.AppendLine($"  <p class=\"muted\">{H(loc.Get(report.HasSoftwareInventory ? "software.empty" : "software.notIncluded"))}</p>");
            sb.AppendLine("</section>");
            return;
        }

        SoftwareInventorySummary swSummary = SoftwareCategorizer.BuildSummary(software);
        int withVersion = swSummary.WithVersionCount;
        int missingVersion = swSummary.TotalCount - withVersion;
        int systemCount = swSummary.SystemScopeCount;
        int userCount = swSummary.UserScopeCount;

        // Every publisher, most frequent first; apps without a publisher are grouped so they can be audited too.
        List<(string Key, string Label, int Count)> publishers = software
            .GroupBy(a => PublisherKey(a.Publisher), StringComparer.Ordinal)
            .Select(g => (Key: g.Key,
                          Label: g.Key == "__none__" ? loc.Get("software.filter.noPublisher") : g.First().Publisher.Trim(),
                          Count: g.Count()))
            .OrderBy(x => x.Key == "__none__" ? 1 : 0)
            .ThenByDescending(x => x.Count)
            .ThenBy(x => x.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();
        const int visiblePublisherChips = 8;

        // Filter state labels for the client-side script (text only, rendered via textContent).
        sb.AppendLine($"  <div id=\"swFilterState\" hidden data-l-category=\"{H(loc.Get("software.col.category"))}\" data-l-publisher=\"{H(loc.Get("software.col.publisher"))}\" data-l-arch=\"{H(loc.Get("software.col.arch"))}\" data-l-scope=\"{H(loc.Get("software.col.scope"))}\" data-l-version=\"{H(loc.Get("software.col.version"))}\" data-l-search=\"{H(loc.Get("software.filter.search"))}\" data-l-showing=\"{H(loc.Get("software.filter.showing"))}\" data-l-more=\"{H(loc.Get("software.filter.morePublishers"))}\" data-l-fewer=\"{H(loc.Get("software.filter.fewerPublishers"))}\" data-l-ver-yes=\"{H(loc.Get("software.filter.versionYes"))}\" data-l-ver-no=\"{H(loc.Get("software.filter.versionNo"))}\" data-l-scope-system=\"{H(loc.Get("software.filterSystem"))}\" data-l-scope-user=\"{H(loc.Get("software.filterUser"))}\"></div>");

        // Summary cards double as filters.
        sb.AppendLine("  <div class=\"sw-summary\">");
        sb.AppendLine($"    <button type=\"button\" class=\"sw-stat sw-stat-btn\" data-sw-reset=\"1\" title=\"{H(loc.Get("software.filter.clear"))}\"><span class=\"sw-stat-l\">{H(loc.Get("software.summary.total"))}</span><strong class=\"sw-stat-v\">{swSummary.TotalCount}</strong></button>");
        sb.AppendLine("    <div class=\"sw-stat sw-stat-split\"><span class=\"sw-stat-l\">64-bit / 32-bit</span><span class=\"sw-stat-pair\">"
            + $"<button type=\"button\" class=\"sw-mini\" data-sw-arch=\"64-bit\" aria-pressed=\"false\">{swSummary.Count64Bit}<small>64</small></button>"
            + $"<button type=\"button\" class=\"sw-mini\" data-sw-arch=\"32-bit\" aria-pressed=\"false\">{swSummary.Count32Bit}<small>32</small></button></span></div>");
        sb.AppendLine($"    <button type=\"button\" class=\"sw-stat sw-stat-btn\" data-sw-action=\"pubs\" aria-controls=\"swPublisherChips\"><span class=\"sw-stat-l\">{H(loc.Get("software.summary.publishers"))}</span><strong class=\"sw-stat-v\">{swSummary.UniquePublisherCount}</strong></button>");
        sb.AppendLine($"    <div class=\"sw-stat sw-stat-split\"><span class=\"sw-stat-l\">{H(loc.Get("software.summary.withVersion"))}</span><span class=\"sw-stat-pair\">"
            + $"<button type=\"button\" class=\"sw-mini\" data-sw-ver=\"yes\" aria-pressed=\"false\" title=\"{H(loc.Get("software.filter.versionYes"))}\">{withVersion}<small>/ {swSummary.TotalCount}</small></button>"
            + (missingVersion > 0
                ? $"<button type=\"button\" class=\"sw-mini sw-mini-warn\" data-sw-ver=\"no\" aria-pressed=\"false\" title=\"{H(loc.Get("software.filter.versionNo"))}\">{missingVersion}<small>{H(loc.Get("software.filter.missing"))}</small></button>"
                : string.Empty)
            + "</span></div>");
        sb.AppendLine("  </div>");

        if (swSummary.CategoryCounts.Count > 0)
        {
            sb.AppendLine("  <div class=\"sw-pubs\" role=\"group\">");
            sb.AppendLine($"    <span class=\"sw-pubs-label\">{H(loc.Get("software.summary.categories"))}</span>");
            foreach (KeyValuePair<string, int> kv in swSummary.CategoryCounts.OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            {
                sb.AppendLine($"    <button type=\"button\" class=\"sw-pub-chip sw-chip-cat\" data-sw-cat=\"{H(kv.Key)}\" aria-pressed=\"false\">{H(SoftwareCategorizer.DisplayCategory(kv.Key, loc))} <em>{kv.Value}</em></button>");
            }
            sb.AppendLine("  </div>");
        }

        if (publishers.Count > 0)
        {
            sb.AppendLine("  <div class=\"sw-pubs\" id=\"swPublisherChips\" role=\"group\">");
            sb.AppendLine($"    <span class=\"sw-pubs-label\">{H(loc.Get("software.summary.topPublishers"))}</span>");
            for (int p = 0; p < publishers.Count; p++)
            {
                (string key, string label, int count) = publishers[p];
                string extra = p >= visiblePublisherChips ? " sw-chip-extra" : string.Empty;
                string none = key == "__none__" ? " sw-chip-none" : string.Empty;
                sb.AppendLine($"    <button type=\"button\" class=\"sw-pub-chip{extra}{none}\" data-sw-pub=\"{H(key)}\" aria-pressed=\"false\">{H(label)} <em>{count}</em></button>");
            }
            if (publishers.Count > visiblePublisherChips)
            {
                sb.AppendLine($"    <button type=\"button\" class=\"sw-more no-print\" data-sw-action=\"pubs\" data-extra=\"{publishers.Count - visiblePublisherChips}\" aria-expanded=\"false\">{H(loc.Format("software.filter.morePublishers", publishers.Count - visiblePublisherChips))}</button>");
            }
            sb.AppendLine("  </div>");
        }

        // Search, scope, architecture & category toolbar (screen-only)
        sb.AppendLine("  <div class=\"sw-toolbar no-print\">");
        sb.AppendLine($"    <input id=\"softwareSearch\" type=\"search\" class=\"sw-search\" placeholder=\"{H(loc.Get("software.searchPlaceholder"))}\" aria-label=\"{H(loc.Get("software.searchPlaceholder"))}\">");
        sb.AppendLine("    <div class=\"sw-toolbar-right\">");
        if (swSummary.CategoryCounts.Count > 1)
        {
            sb.AppendLine($"    <select id=\"softwareCategory\" class=\"sw-select\" aria-label=\"{H(loc.Get("software.col.category"))}\">");
            sb.AppendLine($"      <option value=\"all\">{H(loc.Get("software.filterAllCategories"))} ({software.Count})</option>");
            foreach (KeyValuePair<string, int> kv in swSummary.CategoryCounts)
            {
                sb.AppendLine($"      <option value=\"{H(kv.Key)}\">{H(SoftwareCategorizer.DisplayCategory(kv.Key, loc))} ({kv.Value})</option>");
            }
            sb.AppendLine("    </select>");
        }
        if (swSummary.Count64Bit > 0 && swSummary.Count32Bit > 0)
        {
            sb.AppendLine("    <div class=\"sw-filters seg\">");
            sb.AppendLine($"      <button type=\"button\" class=\"filter-btn sw-arch-btn active\" data-arch=\"all\">{H(loc.Get("software.filterAllArch"))}</button>");
            sb.AppendLine($"      <button type=\"button\" class=\"filter-btn sw-arch-btn\" data-arch=\"64-bit\">64-bit ({swSummary.Count64Bit})</button>");
            sb.AppendLine($"      <button type=\"button\" class=\"filter-btn sw-arch-btn\" data-arch=\"32-bit\">32-bit ({swSummary.Count32Bit})</button>");
            sb.AppendLine("    </div>");
        }
        if (userCount > 0 && systemCount > 0)
        {
            sb.AppendLine("    <div class=\"sw-filters seg\">");
            sb.AppendLine($"      <button type=\"button\" class=\"filter-btn sw-filter-btn active\" data-scope=\"all\">{H(loc.Get("software.filterAll"))} ({software.Count})</button>");
            sb.AppendLine($"      <button type=\"button\" class=\"filter-btn sw-filter-btn\" data-scope=\"system\">{H(loc.Get("software.filterSystem"))} ({systemCount})</button>");
            sb.AppendLine($"      <button type=\"button\" class=\"filter-btn sw-filter-btn\" data-scope=\"user\">{H(loc.Get("software.filterUser"))} ({userCount})</button>");
            sb.AppendLine("    </div>");
        }
        sb.AppendLine("    </div>");
        sb.AppendLine("  </div>");

        // Active filter summary + result count (screen-only)
        sb.AppendLine("  <div class=\"sw-active no-print\" id=\"swActive\">");
        sb.AppendLine($"    <span class=\"sw-count\" id=\"swCount\">{H(loc.Format("software.filter.showing", software.Count, software.Count))}</span>");
        sb.AppendLine("    <span class=\"sw-tags\" id=\"swTags\"></span>");
        sb.AppendLine($"    <button type=\"button\" class=\"sw-clear\" id=\"swClear\" data-sw-reset=\"1\" hidden>{H(loc.Get("software.filter.clear"))}</button>");
        sb.AppendLine($"    <span class=\"sw-hint muted\" id=\"swHint\">{H(loc.Get("software.filter.hint"))}</span>");
        sb.AppendLine("  </div>");

        sb.AppendLine("  <div class=\"table-wrap\"><table id=\"softwareTable\" class=\"data-table sw-table sortable\"><thead><tr>");
        sb.AppendLine("    <th class=\"sw-col-idx\">#</th>");
        sb.AppendLine($"    <th class=\"sw-col-name\">{H(loc.Get("software.col.name"))}</th>");
        sb.AppendLine($"    <th class=\"sw-col-cat\">{H(loc.Get("software.col.category"))}</th>");
        sb.AppendLine($"    <th class=\"sw-col-ver\">{H(loc.Get("software.col.version"))}</th>");
        sb.AppendLine($"    <th class=\"sw-col-pub\">{H(loc.Get("software.col.publisher"))}</th>");
        sb.AppendLine($"    <th class=\"sw-col-date\">{H(loc.Get("software.col.installDate"))}</th>");
        sb.AppendLine($"    <th class=\"sw-col-arch\">{H(loc.Get("software.col.arch"))}</th>");
        sb.AppendLine($"    <th class=\"sw-col-scope\">{H(loc.Get("software.col.scope"))}</th>");
        sb.AppendLine("  </tr></thead><tbody>");

        for (int i = 0; i < software.Count; i++)
        {
            InstalledSoftwareInfo app = software[i];
            string scopeKey = app.Scope.Equals("User", StringComparison.OrdinalIgnoreCase) ? "user" : "system";
            string category = SoftwareCategorizer.ResolveCategory(app);
            bool hasVersion = !string.IsNullOrWhiteSpace(app.Version);
            string pubKey = PublisherKey(app.Publisher);
            string verCell = !hasVersion
                ? "<span class=\"muted\">—</span>"
                : $"<code class=\"{(app.Version.Length > 18 ? "code-wrap" : "code-nowrap")}\">{H(app.Version)}</code>";
            string pubCell = string.IsNullOrWhiteSpace(app.Publisher)
                ? "<span class=\"muted\">—</span>"
                : $"<button type=\"button\" class=\"cell-link\" data-sw-pub=\"{H(pubKey)}\">{H(app.Publisher)}</button>";
            string dateCell = string.IsNullOrWhiteSpace(app.InstallDate)
                ? "<span class=\"muted\">—</span>"
                : $"<span class=\"nowrap\">{H(app.InstallDate)}</span>";
            string archDisplay = SoftwareCategorizer.NormalizeArchitecture(app.Architecture);
            string archKey = string.IsNullOrWhiteSpace(archDisplay) ? "unknown" : archDisplay.ToLowerInvariant();
            string archCell = string.IsNullOrWhiteSpace(app.Architecture)
                ? "<span class=\"muted\">—</span>"
                : $"<button type=\"button\" class=\"pill pill-muted pill-btn\" data-sw-arch=\"{H(archKey)}\">{H(archDisplay)}</button>";
            string scopeDisplay = !string.IsNullOrWhiteSpace(app.InstallSource) ? app.InstallSource : app.Scope;
            string scopeCell = string.IsNullOrWhiteSpace(scopeDisplay)
                ? "<span class=\"muted\">—</span>"
                : $"<span class=\"muted\">{H(scopeDisplay)}</span>";

            sb.AppendLine($"  <tr data-scope=\"{scopeKey}\" data-arch=\"{H(archKey)}\" data-category=\"{H(category)}\" data-publisher=\"{H(pubKey)}\" data-hasver=\"{(hasVersion ? "yes" : "no")}\">");
            sb.AppendLine($"    <td class=\"sw-idx muted\">{i + 1}</td>");
            sb.AppendLine($"    <td><strong>{H(app.Name)}</strong></td>");
            sb.AppendLine($"    <td><button type=\"button\" class=\"pill pill-info pill-btn\" data-sw-cat=\"{H(category)}\">{H(SoftwareCategorizer.DisplayCategory(category, loc))}</button></td>");
            sb.AppendLine($"    <td>{verCell}</td>");
            sb.AppendLine($"    <td>{pubCell}</td>");
            sb.AppendLine($"    <td>{dateCell}</td>");
            sb.AppendLine($"    <td>{archCell}</td>");
            sb.AppendLine($"    <td>{scopeCell}</td>");
            sb.AppendLine("  </tr>");
        }
        sb.AppendLine("  </tbody></table></div>");
        sb.AppendLine($"  <p class=\"sw-empty muted no-print\" id=\"swEmpty\" hidden>{H(loc.Get("software.filter.noResults"))}</p>");
        sb.AppendLine("</section>");
    }

    private static void AppendNetworkSection(StringBuilder sb, FullDeviceReport report, ILocalizer loc)
    {
        sb.AppendLine("<section id=\"network\" class=\"section\">");
        sb.AppendLine($"  <h2 class=\"section-title\">{SafeTextEncoder.HtmlEncode(loc.Get("nav.section.network"))}</h2>");
        if (report.Core.NetworkAdapters.Count == 0)
        {
            sb.AppendLine($"  <p class=\"muted\">{SafeTextEncoder.HtmlEncode(loc.Get("common.disconnected"))}</p>");
        }
        else
        {
            sb.AppendLine("  <div class=\"table-wrap\"><table class=\"data-table sortable\"><thead><tr>");
            foreach (string h in new[] {
                loc.Get("net.col.adapter"), loc.Get("net.col.typeStatus"), loc.Get("net.col.ip"),
                loc.Get("net.col.mac"), loc.Get("net.col.gateway"), loc.Get("net.col.dns"),
                loc.Get("net.col.linkSpeed"), loc.Get("net.col.dhcp") })
            {
                sb.AppendLine($"    <th>{SafeTextEncoder.HtmlEncode(h)}</th>");
            }
            sb.AppendLine("  </tr></thead><tbody>");
            foreach (NetworkAdapterInfo n in report.Core.NetworkAdapters)
            {
                string adapterTitle = !string.IsNullOrWhiteSpace(n.Name) && !n.Name.Equals(n.Description, StringComparison.OrdinalIgnoreCase)
                    ? $"<strong>{SafeTextEncoder.HtmlEncode(n.Name)}</strong><div class=\"muted\" style=\"font-size:11.5px\">{SafeTextEncoder.HtmlEncode(n.Description)}</div>"
                    : $"<strong>{SafeTextEncoder.HtmlEncode(n.Description)}</strong>";

                string typeTag = !string.IsNullOrWhiteSpace(n.MediaKind)
                    ? $"{n.AdapterCategory} · {n.MediaKind}"
                    : n.AdapterCategory;
                string statusPillCls = n.IsUp ? "pill-ok" : "pill-muted";
                string statusLabel = n.IsUp ? loc.Get("common.connected") : loc.Get("common.disconnected");
                string vlanNote = !string.IsNullOrWhiteSpace(n.VlanId)
                    ? $" <span class=\"pill pill-info\">VLAN {SafeTextEncoder.HtmlEncode(n.VlanId)}</span>"
                    : string.Empty;

                string ipBlock;
                if (!string.IsNullOrWhiteSpace(n.Ipv4Addresses) || !string.IsNullOrWhiteSpace(n.Ipv6Addresses))
                {
                    var ipParts = new List<string>();
                    if (!string.IsNullOrWhiteSpace(n.Ipv4Addresses)) ipParts.Add($"<div><strong>IPv4:</strong> {RenderCodeOrDash(n.Ipv4Addresses, allowWrap: true)}</div>");
                    if (!string.IsNullOrWhiteSpace(n.SubnetMasks)) ipParts.Add($"<div class=\"muted\" style=\"font-size:11px\">Mask: {SafeTextEncoder.HtmlEncode(n.SubnetMasks)}</div>");
                    if (!string.IsNullOrWhiteSpace(n.Ipv6Addresses)) ipParts.Add($"<div><strong>IPv6:</strong> {RenderCodeOrDash(n.Ipv6Addresses, allowWrap: true)}</div>");
                    ipBlock = string.Join(string.Empty, ipParts);
                }
                else
                {
                    ipBlock = RenderCodeOrDash(n.IpAddresses, allowWrap: true);
                }

                sb.AppendLine("  <tr>");
                sb.AppendLine($"    <td>{adapterTitle}</td>");
                sb.AppendLine($"    <td><div><span class=\"pill {statusPillCls}\">{SafeTextEncoder.HtmlEncode(statusLabel)}</span>{vlanNote}</div><div class=\"muted\" style=\"font-size:11.5px;margin-top:2px\">{SafeTextEncoder.HtmlEncode(typeTag)}</div></td>");
                sb.AppendLine($"    <td>{ipBlock}</td>");
                sb.AppendLine($"    <td>{RenderCodeOrDash(n.MacAddress, allowWrap: false)}</td>");
                sb.AppendLine($"    <td>{RenderCodeOrDash(n.DefaultGateway, allowWrap: n.DefaultGateway.Length > 18)}</td>");
                sb.AppendLine($"    <td>{RenderCodeOrDash(n.DnsServers, allowWrap: n.DnsServers.Length > 20)}</td>");
                sb.AppendLine($"    <td class=\"nowrap\">{SafeTextEncoder.HtmlEncode(string.IsNullOrWhiteSpace(n.LinkSpeed) ? loc.Get("common.unavailable") : n.LinkSpeed)}</td>");
                sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(n.DhcpEnabled ? loc.Get("common.yes") : loc.Get("common.no"))}</td>");
                sb.AppendLine("  </tr>");
            }
            sb.AppendLine("  </tbody></table></div>");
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

                AppendKvTable(sb, [
                    (loc.Get("net.probeStatus"), loc.Get("net.probePerformed")),
                    (loc.Get("health.gatewayPing"), gwVal),
                    (loc.Get("health.dnsCheck"), dnsVal)
                ], loc);
            }
            else if (!report.Telemetry.NetworkProbeExecuted)
            {
                AppendKvTable(sb, [
                    (loc.Get("net.probeStatus"), loc.Get("net.probeSkipped"))
                ], loc);
            }
        }

        sb.AppendLine("</section>");
    }

    private static void AppendFindingsSection(StringBuilder sb, HealthAnalysisResult health, ILocalizer loc)
    {
        sb.AppendLine("<section id=\"findings\" class=\"section\">");
        sb.AppendLine($"  <h2 class=\"section-title\">{SafeTextEncoder.HtmlEncode(loc.Get("nav.section.findings"))} ({health.Findings.Count})</h2>");

        if (health.Findings.Count == 0)
        {
            sb.AppendLine($"  <p class=\"muted\">{SafeTextEncoder.HtmlEncode(loc.Get("finding.empty"))}</p>");
            sb.AppendLine("</section>");
            return;
        }

        sb.AppendLine("  <div class=\"filter-bar no-print\">");
        sb.AppendLine($"    <button type=\"button\" class=\"filter-btn active\" data-sev=\"all\">{SafeTextEncoder.HtmlEncode(loc.Get("finding.filterAll"))} ({health.Findings.Count})</button>");
        sb.AppendLine($"    <button type=\"button\" class=\"filter-btn\" data-sev=\"critical\">{SafeTextEncoder.HtmlEncode(loc.Get("severity.critical"))} ({health.CriticalCount})</button>");
        sb.AppendLine($"    <button type=\"button\" class=\"filter-btn\" data-sev=\"high\">{SafeTextEncoder.HtmlEncode(loc.Get("severity.high"))} ({health.HighCount})</button>");
        sb.AppendLine($"    <button type=\"button\" class=\"filter-btn\" data-sev=\"medium\">{SafeTextEncoder.HtmlEncode(loc.Get("severity.medium"))} ({health.MediumCount})</button>");
        sb.AppendLine($"    <button type=\"button\" class=\"filter-btn\" data-sev=\"low\">{SafeTextEncoder.HtmlEncode(loc.Get("severity.low"))} ({health.LowCount})</button>");
        sb.AppendLine($"    <button type=\"button\" class=\"filter-btn\" data-sev=\"info\">{SafeTextEncoder.HtmlEncode(loc.Get("severity.info"))} ({health.InfoCount})</button>");
        sb.AppendLine("  </div>");

        sb.AppendLine("  <div class=\"table-wrap\"><table id=\"findingsTable\" class=\"data-table\"><thead><tr>");
        foreach (string h in new[] {
            loc.Get("finding.col.severity"), loc.Get("finding.col.title"), loc.Get("finding.col.component"),
            loc.Get("finding.col.current"), loc.Get("finding.col.cause"), loc.Get("finding.col.recommendation") })
        {
            sb.AppendLine($"    <th>{SafeTextEncoder.HtmlEncode(h)}</th>");
        }
        sb.AppendLine("  </tr></thead><tbody>");

        foreach (HealthFinding f in health.Findings)
        {
            (string sevKey, string sevLabel) = MapSeverity(f.Severity, loc);
            sb.AppendLine($"  <tr data-severity=\"{sevKey}\">");
            sb.AppendLine($"    <td><span class=\"sev sev-{sevKey}\">{SafeTextEncoder.HtmlEncode(sevLabel)}</span></td>");
            sb.AppendLine($"    <td><strong>{SafeTextEncoder.HtmlEncode(f.Title)}</strong><div class=\"muted\" style=\"font-size:12px\">{SafeTextEncoder.HtmlEncode(f.StandardReference)}</div></td>");
            sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(f.Component)}</td>");
            sb.AppendLine($"    <td><span class=\"val-chip\">{SafeTextEncoder.HtmlEncode(f.CurrentValue)}</span></td>");
            sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(f.CauseAndRisk)}</td>");
            sb.AppendLine($"    <td>{SafeTextEncoder.HtmlEncode(f.Recommendation)}</td>");
            sb.AppendLine("  </tr>");
        }

        sb.AppendLine("  </tbody></table></div>");
        sb.AppendLine("</section>");
    }

    private static void AppendRecommendationsSection(StringBuilder sb, HealthAnalysisResult health, ILocalizer loc)
    {
        sb.AppendLine("<section id=\"recommendations\" class=\"section\">");
        sb.AppendLine($"  <h2 class=\"section-title\">{SafeTextEncoder.HtmlEncode(loc.Get("nav.section.recommendations"))}</h2>");
        List<HealthFinding> actionable = health.Findings.Where(f => f.Severity >= FindingSeverity.Low).ToList();
        if (actionable.Count == 0)
        {
            sb.AppendLine($"  <p class=\"muted\">{SafeTextEncoder.HtmlEncode(loc.Get("rec.empty"))}</p>");
        }
        else
        {
            sb.AppendLine("  <div class=\"rec-list\">");
            foreach (HealthFinding f in actionable)
            {
                (string sevKey, string sevLabel) = MapSeverity(f.Severity, loc);
                sb.AppendLine("    <div class=\"rec-card\">");
                sb.AppendLine($"      <div class=\"rec-head\"><span class=\"sev sev-{sevKey}\">{SafeTextEncoder.HtmlEncode(sevLabel)}</span> <strong>{SafeTextEncoder.HtmlEncode(f.Title)}</strong></div>");
                sb.AppendLine($"      <p><strong>{SafeTextEncoder.HtmlEncode(loc.Get("rec.action"))}:</strong> {SafeTextEncoder.HtmlEncode(f.Recommendation)}</p>");
                sb.AppendLine($"      <p class=\"muted\"><strong>{SafeTextEncoder.HtmlEncode(loc.Get("rec.verification"))}:</strong> {SafeTextEncoder.HtmlEncode(f.AdvancedInvestigation)}</p>");
                sb.AppendLine("    </div>");
            }
            sb.AppendLine("  </div>");
        }

        sb.AppendLine("</section>");
    }

    private static void AppendWarningsAndFooter(StringBuilder sb, FullDeviceReport report, ILocalizer loc)
    {
        sb.AppendLine("<div class=\"closing-block\">");
        if (report.Warnings.Count == 0)
        {
            sb.AppendLine("<section class=\"section section-compact\">");
            sb.AppendLine($"  <div class=\"warn-ok-line\"><strong>{SafeTextEncoder.HtmlEncode(loc.Get("health.warningsTitle"))}:</strong> <span class=\"muted\">{SafeTextEncoder.HtmlEncode(loc.Get("health.noCollectionWarnings"))}</span></div>");
            sb.AppendLine("</section>");
        }
        else
        {
            sb.AppendLine("<section class=\"section\">");
            sb.AppendLine($"  <h2 class=\"section-title\">{SafeTextEncoder.HtmlEncode(loc.Get("health.warningsTitle"))} ({report.Warnings.Count})</h2>");
            sb.AppendLine("  <ul class=\"factor-list\">");
            foreach (CollectionWarning w in report.Warnings)
            {
                sb.AppendLine($"    <li><strong>[{SafeTextEncoder.HtmlEncode(w.Category)}] {SafeTextEncoder.HtmlEncode(w.FieldName)}:</strong> {SafeTextEncoder.HtmlEncode(w.Reason)}</li>");
            }
            sb.AppendLine("  </ul>");
            sb.AppendLine("</section>");
        }

        sb.AppendLine("<footer class=\"report-footer\">");
        sb.AppendLine($"  <p>{SafeTextEncoder.HtmlEncode(loc.Get("common.standardsDisclaimer"))}</p>");
        sb.AppendLine($"  <p class=\"muted\">{SafeTextEncoder.HtmlEncode(loc.Get("app.fullTitle"))} v{SafeTextEncoder.HtmlEncode(report.AppVersion)} · {SafeTextEncoder.HtmlEncode(loc.Get("about.createdBy"))} · {report.GeneratedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}</p>");
        sb.AppendLine("</footer>");
        sb.AppendLine("</div>");
    }

    private static string RenderCodeOrDash(string? value, bool allowWrap = false)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "<span class=\"muted\">—</span>";
        }

        string cls = allowWrap ? "code-wrap" : "code-nowrap";
        return $"<code class=\"{cls}\">{SafeTextEncoder.HtmlEncode(value)}</code>";
    }

    private static void AppendKvTable(StringBuilder sb, IEnumerable<(string Key, string Value)> rows, ILocalizer loc)
    {
        sb.AppendLine("  <div class=\"table-wrap\"><table class=\"data-table kv-table\"><tbody>");
        foreach ((string k, string v) in rows)
        {
            string val = string.IsNullOrWhiteSpace(v) ? loc.Get("common.unavailable") : v;
            sb.AppendLine($"  <tr><th>{SafeTextEncoder.HtmlEncode(k)}</th><td>{SafeTextEncoder.HtmlEncode(val)}</td></tr>");
        }
        sb.AppendLine("  </tbody></table></div>");
    }

    private static void AppendVerifiedKvTable(StringBuilder sb, IEnumerable<(string Key, string Value, DataReliability? Rel)> rows, ILocalizer loc)
    {
        sb.AppendLine("  <div class=\"table-wrap\"><table class=\"data-table kv-table\"><tbody>");
        foreach ((string k, string v, DataReliability? rel) in rows)
        {
            string val = string.IsNullOrWhiteSpace(v) ? loc.Get("common.unverified") : v;
            string badge = rel.HasValue ? $" <span style=\"float:right\">{RenderReliabilityPill(rel.Value, loc)}</span>" : string.Empty;
            sb.AppendLine($"  <tr><th>{SafeTextEncoder.HtmlEncode(k)}</th><td>{SafeTextEncoder.HtmlEncode(val)}{badge}</td></tr>");
        }
        sb.AppendLine("  </tbody></table></div>");
    }

    private static DataReliability? GetRel(CoreInventoryData c, string key) =>
        c.FieldReliabilities.TryGetValue(key, out DataReliability rel) ? rel : null;

    /// <summary>
    /// Localizes a handover physical condition code ("Good", "MinorWear", "Damaged"); returns empty when unspecified/unknown.
    /// </summary>
    public static string LocalizePhysicalCondition(string? code, ILocalizer loc) => (code ?? string.Empty).Trim() switch
    {
        var c when c.Equals("Good", StringComparison.OrdinalIgnoreCase) => loc.Get("handover.condition.good"),
        var c when c.Equals("MinorWear", StringComparison.OrdinalIgnoreCase) => loc.Get("handover.condition.minorWear"),
        var c when c.Equals("Damaged", StringComparison.OrdinalIgnoreCase) => loc.Get("handover.condition.damaged"),
        _ => string.Empty
    };

    /// <summary>
    /// Single source of truth for the corporate handover rows shown in Standard/Advanced HTML, PDF, DOCX and CSV outputs,
    /// so every format lists the same non-empty fields in the same order.
    /// </summary>
    public static List<(string Key, string Value)> BuildHandoverRows(CorporateHandoverMetadata? h, ILocalizer loc)
    {
        var rows = new List<(string Key, string Value)>();
        if (h is null || !h.HasAnyValue)
        {
            return rows;
        }

        void Add(string key, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value)) rows.Add((loc.Get(key), value.Trim()));
        }

        Add("handover.organization", h.OrganizationName);
        Add("handover.department", h.Department);
        Add("handover.assetTag", h.AssetTag);
        Add("handover.assignedTo", h.AssignedTo);
        Add("handover.technicianName", h.TechnicianName);
        Add("handover.physicalCondition", LocalizePhysicalCondition(h.PhysicalCondition, loc));
        Add("handover.notes", h.Notes);
        return rows;
    }

    public static string LocalizeReliability(DataReliability rel, ILocalizer loc) => rel switch
    {
        DataReliability.Verified => loc.Get("reliability.verified"),
        DataReliability.Supported => loc.Get("reliability.supported"),
        DataReliability.Unverified => loc.Get("reliability.unverified"),
        DataReliability.Conflicting => loc.Get("reliability.conflicting"),
        _ => loc.Get("reliability.unavailable")
    };

    internal static string FormatSerialStatusBadge(SerialVerificationStatus status, ILocalizer loc) => status switch
    {
        SerialVerificationStatus.Verified => loc.Get("serial.status.verified"),
        SerialVerificationStatus.Detected => loc.Get("serial.status.detected"),
        SerialVerificationStatus.Conflicting => loc.Get("serial.status.conflicting"),
        SerialVerificationStatus.InvalidPlaceholder => loc.Get("serial.status.placeholder"),
        SerialVerificationStatus.Missing => loc.Get("serial.status.missing"),
        _ => loc.Get("serial.status.unavailable")
    };

    internal static string FormatSerialStatusFallback(SerialVerificationResult? sv, ILocalizer loc)
    {
        if (sv is null || sv.Sources.Count == 0) return loc.Get("common.unverified");
        return FormatSerialStatusBadge(sv.Status, loc);
    }

    private static string RenderReliabilityPill(DataReliability rel, ILocalizer loc)
    {
        string cls = rel switch
        {
            DataReliability.Verified => "pill-ok",
            DataReliability.Supported => "pill-info",
            DataReliability.Unverified => "pill-warn",
            DataReliability.Conflicting => "pill-err",
            _ => "pill-muted"
        };
        return $"<span class=\"pill {cls}\">{SafeTextEncoder.HtmlEncode(LocalizeReliability(rel, loc))}</span>";
    }

    private static string LocalizeDiskHealth(string raw, ILocalizer loc)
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

    public static (string Key, string Label) MapSeverity(FindingSeverity sev, ILocalizer loc) => sev switch
    {
        FindingSeverity.Critical => ("critical", loc.Get("severity.critical")),
        FindingSeverity.High => ("high", loc.Get("severity.high")),
        FindingSeverity.Medium => ("medium", loc.Get("severity.medium")),
        FindingSeverity.Low => ("low", loc.Get("severity.low")),
        _ => ("info", loc.Get("severity.info"))
    };

    private static string GetScoreColor(int score) => score switch
    {
        >= 90 => "#15803D",
        >= 75 => "#0284C7",
        >= 60 => "#D97706",
        >= 40 => "#EA580C",
        _ => "#DC2626"
    };

    private static string ResolveOverallSecurityPosture(FullDeviceReport report, ILocalizer loc, out string color)
    {
        SecuritySummary s = report.Core.Security;
        if (s.AntivirusActive == false || report.Health?.CriticalCount > 0)
        {
            color = "#DC2626";
            return loc.Get("overview.securityRisk");
        }

        if (s.BitLockerProtected == false || s.SecureBootEnabled == false || report.Health?.HighCount > 0)
        {
            color = "#D97706";
            return loc.Get("overview.securityAttention");
        }

        color = "#15803D";
        return loc.Get("overview.securityGood");
    }

    private const string EmbeddedCss = """
        :root {
          --bg: #F1F5F9;
          --surface: #FFFFFF;
          --navy: #0F2942;
          --accent: #1D4ED8;
          --border: #E2E8F0;
          --text: #0F172A;
          --muted: #475569;
          --radius: 12px;
        }
        * { box-sizing: border-box; }
        html { scroll-behavior: smooth; }
        body { margin: 0; font-family: "Segoe UI", system-ui, -apple-system, sans-serif; background: var(--bg); color: var(--text); line-height: 1.5; }
        .topbar { position: sticky; top: 0; z-index: 100; background: var(--navy); color: #fff; box-shadow: 0 2px 10px rgba(15,41,66,.2); }
        .topbar-inner { max-width: 1320px; margin: 0 auto; padding: 14px 20px; display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 12px; }
        .brand { display: flex; align-items: center; gap: 12px; }
        .brand-logo { width: 42px; height: 42px; border-radius: 10px; background: rgba(255,255,255,.08); display: flex; align-items: center; justify-content: center; padding: 2px; flex-shrink: 0; }
        .brand-logo img { display: block; width: 38px; height: 38px; object-fit: contain; }
        .brand-mark { width: 40px; height: 40px; border-radius: 10px; background: linear-gradient(135deg,#38BDF8,#1D4ED8); display: flex; align-items: center; justify-content: center; font-weight: 800; font-size: 16px; }
        .topbar h1 { margin: 0; font-size: 18px; font-weight: 700; }
        .subtitle { margin: 2px 0 0; font-size: 12px; color: #CBD5E1; }
        .topbar-actions { display: flex; gap: 8px; align-items: center; }
        .search-input { padding: 7px 12px; border-radius: 8px; border: 1px solid #334155; background: #1E3A5F; color: #fff; font-size: 13px; min-width: 200px; }
        .search-input::placeholder { color: #94A3B8; }
        .btn-print { padding: 7px 14px; border-radius: 8px; border: 1px solid #38BDF8; background: #0284C7; color: #fff; font-weight: 600; font-size: 13px; cursor: pointer; }
        .btn-print:hover { background: #0369A1; }
        .sticky-nav { background: #163654; border-top: 1px solid rgba(255,255,255,.1); overflow-x: auto; }
        .nav-inner { max-width: 1320px; margin: 0 auto; padding: 0 16px; display: flex; gap: 4px; white-space: nowrap; }
        .nav-link { color: #CBD5E1; text-decoration: none; font-size: 13px; font-weight: 500; padding: 10px 12px; border-bottom: 3px solid transparent; transition: all .15s; }
        .nav-link:hover { color: #fff; }
        .nav-link.active { color: #fff; border-bottom-color: #38BDF8; font-weight: 600; }
        .container { max-width: 1320px; margin: 20px auto 48px; padding: 0 20px; }
        .readonly-banner { background: #EFF6FF; border: 1px solid #BFDBFE; color: #1E3A8A; padding: 10px 14px; border-radius: 10px; font-size: 13px; margin-bottom: 18px; }
        .section { background: var(--surface); border: 1px solid var(--border); border-radius: var(--radius); padding: 20px 22px; margin-bottom: 18px; scroll-margin-top: 120px; box-shadow: 0 1px 3px rgba(15,23,42,.04); }
        .section-title { margin: 0 0 14px; font-size: 17px; color: var(--navy); border-bottom: 1px solid #E2E8F0; padding-bottom: 10px; display: flex; align-items: center; gap: 10px; letter-spacing: -.005em; }
        .section-title::before { content: ""; width: 4px; height: 18px; border-radius: 2px; background: linear-gradient(180deg, #38BDF8, var(--accent)); flex-shrink: 0; }
        .sub-title { margin: 18px 0 8px; font-size: 14px; color: #1E293B; }
        .kpi-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(230px, 1fr)); gap: 12px; }
        .kpi-card { background: #F8FAFC; border: 1px solid var(--border); border-radius: 10px; padding: 14px; }
        .kpi-highlight { background: #F0F9FF; border-color: #BAE6FD; }
        .kpi-label { font-size: 11px; text-transform: uppercase; letter-spacing: .04em; color: var(--muted); font-weight: 600; }
        .kpi-value { font-size: 15px; font-weight: 700; color: var(--text); margin-top: 4px; word-break: break-word; }
        .kpi-sub { font-size: 12px; color: var(--muted); margin-top: 4px; }
        .table-wrap { overflow-x: auto; margin-top: 8px; }
        .data-table { width: 100%; border-collapse: collapse; font-size: 13px; }
        .data-table th, .data-table td { border: 1px solid var(--border); padding: 9px 11px; text-align: left; vertical-align: top; }
        .data-table thead th { background: #F8FAFC; color: var(--navy); font-weight: 600; cursor: pointer; user-select: none; }
        .kv-table th { width: 240px; background: #F8FAFC; color: var(--navy); font-weight: 600; }
        .data-table tbody tr:hover, .sw-table tbody tr:nth-child(even):hover { background: #EFF6FF; }
        .sortable thead th::after { content: " \2195"; color: #CBD5E1; font-size: 10px; font-weight: 400; }
        .sortable thead th:hover { background: #EEF2F7; }
        .data-table thead th { text-transform: none; font-size: 12.5px; }
        code { background: #F1F5F9; padding: 2px 5px; border-radius: 4px; font-size: 12px; font-family: Consolas, "Cascadia Mono", monospace; }
        .code-nowrap { white-space: nowrap; }
        .code-wrap { overflow-wrap: anywhere; word-break: break-word; }
        .nowrap { white-space: nowrap; }
        .val-chip { display: inline-block; background: #F1F5F9; border: 1px solid #E2E8F0; color: #0F172A; padding: 2px 7px; border-radius: 5px; font-size: 12px; font-weight: 600; overflow-wrap: break-word; word-break: normal; }
        .section-compact { padding: 12px 18px; }
        .warn-ok-line { font-size: 13px; color: var(--navy); }
        [hidden] { display: none !important; }
        button:focus-visible, .nav-link:focus-visible { outline: 2px solid #38BDF8; outline-offset: 2px; }
        .sw-summary { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 10px; margin-bottom: 14px; }
        .sw-stat { font: inherit; text-align: left; color: inherit; background: linear-gradient(180deg, #FFFFFF, #F8FAFC); border: 1px solid var(--border); border-top: 3px solid var(--accent); border-radius: 10px; padding: 10px 14px; display: flex; flex-direction: column; gap: 4px; }
        .sw-stat-btn { cursor: pointer; transition: border-color .15s, box-shadow .15s, transform .15s; }
        .sw-stat-btn:hover { border-color: #93C5FD; box-shadow: 0 4px 12px rgba(29,78,216,.10); transform: translateY(-1px); }
        .sw-stat-l { font-size: 11px; text-transform: uppercase; letter-spacing: .05em; color: var(--muted); font-weight: 700; }
        .sw-stat-v { font-size: 22px; font-weight: 700; color: var(--navy); line-height: 1.15; font-variant-numeric: tabular-nums; }
        .sw-stat-pair { display: flex; flex-wrap: wrap; gap: 6px; }
        .sw-mini { font: inherit; font-size: 18px; font-weight: 700; line-height: 1.2; color: var(--navy); background: #fff; border: 1px solid var(--border); border-radius: 8px; padding: 2px 10px; cursor: pointer; display: inline-flex; align-items: baseline; gap: 5px; font-variant-numeric: tabular-nums; transition: background .15s, border-color .15s; }
        .sw-mini small { font-size: 11px; font-weight: 600; color: var(--muted); }
        .sw-mini:hover { border-color: #93C5FD; background: #EFF6FF; }
        .sw-mini-warn { color: #B45309; }
        .sw-mini.on { background: var(--accent); border-color: var(--accent); color: #fff; }
        .sw-mini.on small { color: #DBEAFE; }
        .sw-pubs { display: flex; flex-wrap: wrap; align-items: center; gap: 6px; margin-bottom: 10px; font-size: 12px; }
        .sw-pubs-label { color: var(--muted); font-weight: 700; font-size: 11px; text-transform: uppercase; letter-spacing: .05em; min-width: 150px; }
        .sw-pub-chip { font: inherit; font-size: 12px; background: #fff; border: 1px solid #CBD5E1; color: #1E293B; padding: 3px 4px 3px 11px; border-radius: 999px; cursor: pointer; display: inline-flex; align-items: center; gap: 6px; transition: border-color .15s, color .15s, background .15s; }
        .sw-pub-chip em { font-style: normal; font-weight: 700; font-size: 11px; color: var(--muted); background: #F1F5F9; border-radius: 999px; padding: 0 7px; }
        .sw-pub-chip:hover { border-color: var(--accent); color: var(--accent); }
        .sw-pub-chip.on { background: var(--navy); border-color: var(--navy); color: #fff; }
        .sw-pub-chip.on em { background: rgba(255,255,255,.2); color: #fff; }
        .sw-chip-none { border-style: dashed; }
        .sw-chip-extra { display: none; }
        .sw-pubs.expanded .sw-chip-extra { display: inline-flex; }
        .sw-more { font: inherit; font-size: 12px; font-weight: 600; background: none; border: none; color: var(--accent); cursor: pointer; padding: 3px 6px; text-decoration: underline; text-underline-offset: 2px; }
        .sw-toolbar { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 8px; margin: 14px 0 8px; padding: 10px; background: #F8FAFC; border: 1px solid var(--border); border-radius: 10px; }
        .sw-toolbar-right { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; }
        .sw-search { padding: 7px 11px; border-radius: 8px; border: 1px solid #CBD5E1; background: #fff; color: var(--text); font-size: 13px; min-width: 240px; flex: 1; max-width: 420px; }
        .sw-search:focus, .sw-select:focus { outline: 2px solid #93C5FD; outline-offset: 1px; border-color: var(--accent); }
        .sw-filters { display: flex; flex-wrap: wrap; gap: 6px; }
        .seg { gap: 0; }
        .seg .filter-btn { border-radius: 0; margin-left: -1px; }
        .seg .filter-btn:first-child { border-radius: 999px 0 0 999px; margin-left: 0; }
        .seg .filter-btn:last-child { border-radius: 0 999px 999px 0; }
        .sw-select { padding: 6px 10px; border-radius: 8px; border: 1px solid #CBD5E1; background: #fff; color: inherit; font: inherit; font-size: 12.5px; max-width: 260px; }
        .sw-active { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; min-height: 28px; margin-bottom: 8px; font-size: 12px; }
        .sw-count { font-weight: 700; color: var(--navy); }
        .sw-tags { display: flex; flex-wrap: wrap; gap: 6px; }
        .sw-tag { font: inherit; font-size: 12px; background: #EFF6FF; border: 1px solid #BFDBFE; color: #1E40AF; padding: 2px 10px; border-radius: 999px; cursor: pointer; }
        .sw-tag:hover { background: #DBEAFE; }
        .sw-clear { font: inherit; font-size: 12px; font-weight: 600; color: #B91C1C; background: none; border: none; cursor: pointer; text-decoration: underline; text-underline-offset: 2px; }
        .sw-empty { text-align: center; padding: 18px; border: 1px dashed var(--border); border-radius: 10px; margin-top: 8px; }
        .pill-btn { font: inherit; font-size: 11px; font-weight: 600; border: 1px solid transparent; cursor: pointer; line-height: 1.5; }
        .pill-btn:hover { border-color: currentColor; }
        .pill-btn.on { box-shadow: 0 0 0 2px var(--accent); }
        .cell-link { font: inherit; color: inherit; background: none; border: none; padding: 0; text-align: left; cursor: pointer; border-bottom: 1px dashed #94A3B8; }
        .cell-link:hover, .cell-link.on { color: var(--accent); border-bottom-color: var(--accent); }
        .sw-table { table-layout: fixed; min-width: 960px; }
        .sw-table tbody tr:nth-child(even) { background: #FAFBFD; }
        .sw-col-idx { width: 44px; text-align: right; }
        .sw-col-name { width: 24%; }
        .sw-col-cat { width: 12%; }
        .sw-col-ver { width: 12%; }
        .sw-col-pub { width: 18%; }
        .sw-col-date { width: 10%; }
        .sw-col-arch { width: 8%; }
        .sw-col-scope { width: 12%; }
        .sw-idx { text-align: right; font-variant-numeric: tabular-nums; }
        .muted { color: var(--muted); }
        .pill { display: inline-block; padding: 2px 8px; border-radius: 999px; font-size: 11px; font-weight: 600; }
        .pill-ok { background: #DCFCE7; color: #166534; }
        .pill-info { background: #E0F2FE; color: #075985; }
        .pill-warn { background: #FEF3C7; color: #92400E; }
        .pill-err { background: #FEE2E2; color: #991B1B; }
        .pill-muted { background: #E2E8F0; color: #475569; }
        .sev { display: inline-block; padding: 3px 9px; border-radius: 6px; font-size: 11px; font-weight: 700; text-transform: uppercase; }
        .sev-critical { background: #FEE2E2; color: #991B1B; }
        .sev-high { background: #FFEDD5; color: #9A3412; }
        .sev-medium { background: #FEF3C7; color: #92400E; }
        .sev-low { background: #DBEAFE; color: #1E40AF; }
        .sev-info { background: #E2E8F0; color: #334155; }
        .health-grid { display: grid; grid-template-columns: 260px 1fr; gap: 16px; align-items: stretch; }
        .card { background: #F8FAFC; border: 1px solid var(--border); border-radius: 10px; padding: 16px; }
        .card h3 { margin: 0 0 12px; font-size: 14px; color: var(--navy); }
        .gauge-card { display: flex; flex-direction: column; align-items: center; justify-content: center; }
        .gauge-svg { width: 150px; height: 150px; }
        .bar-row { margin-bottom: 10px; }
        .bar-meta { display: flex; justify-content: space-between; font-size: 12px; margin-bottom: 4px; }
        .bar-track { height: 8px; background: #E2E8F0; border-radius: 999px; overflow: hidden; }
        .bar-fill { height: 100%; border-radius: 999px; }
        .factor-list { margin: 0; padding-left: 20px; font-size: 13px; }
        .factor-list li { margin-bottom: 5px; }
        .filter-bar { display: flex; flex-wrap: wrap; gap: 6px; margin-bottom: 12px; }
        .filter-btn { padding: 5px 11px; border-radius: 999px; border: 1px solid #CBD5E1; background: #fff; color: #334155; font-size: 12px; font-weight: 600; cursor: pointer; }
        .filter-btn.active { background: var(--navy); color: #fff; border-color: var(--navy); }
        .rec-list { display: grid; gap: 10px; }
        .rec-card { border: 1px solid var(--border); border-left: 4px solid var(--accent); border-radius: 8px; padding: 12px 14px; background: #F8FAFC; }
        .rec-head { margin-bottom: 6px; font-size: 14px; }
        .rec-card p { margin: 4px 0; font-size: 13px; }
        .report-footer { text-align: center; font-size: 12px; color: var(--muted); padding: 14px; }
        @media (max-width: 820px) {
          .health-grid { grid-template-columns: 1fr; }
          .kv-table th { width: 150px; }
          .search-input { min-width: 140px; }
          .sw-summary { grid-template-columns: repeat(2, minmax(0, 1fr)); }
          .sw-pubs-label { min-width: 0; width: 100%; }
          .sw-search { min-width: 0; max-width: none; width: 100%; }
        }
        @media print {
          * { -webkit-print-color-adjust: exact !important; print-color-adjust: exact !important; }
          body { background: #fff; font-size: 9.2pt; line-height: 1.4; }
          .no-print { display: none !important; }
          .topbar { position: static; box-shadow: none; border-radius: 8px; margin-bottom: 10px; }
          .topbar-inner { padding: 10px 14px; }
          .container { margin: 0; padding: 0; max-width: 100%; }
          .section { box-shadow: none; border-color: #CBD5E1; padding: 10px 12px; margin-bottom: 8px; break-inside: auto; page-break-inside: auto; }
          .section-compact { padding: 7px 12px; margin-bottom: 6px; }
          .section-title, .sub-title { break-after: avoid; page-break-after: avoid; }
          .kpi-grid { grid-template-columns: repeat(4, 1fr); gap: 8px; }
          .kpi-card, .card, .rec-card, .health-grid, .sw-summary, .closing-block { break-inside: avoid; page-break-inside: avoid; }
          .data-table { font-size: 8.4pt; width: 100%; }
          .data-table thead { display: table-header-group; }
          .data-table tr { break-inside: avoid; page-break-inside: avoid; }
          .data-table th { padding: 4.5px 6.5px; overflow-wrap: normal; word-break: normal; }
          .data-table td { padding: 4.5px 6.5px; overflow-wrap: break-word; word-break: normal; }
          .data-table td code { font-size: 7.6pt; }
          .data-table td code.code-nowrap { white-space: nowrap; }
          .data-table td code.code-wrap { overflow-wrap: anywhere; }
          .val-chip { font-size: 8pt; padding: 1.5px 5px; }
          .pill, .sev { white-space: nowrap; }
          .sw-summary { grid-template-columns: repeat(4, 1fr); gap: 6px; margin-bottom: 8px; }
          .sw-stat { padding: 5px 8px; border-top-width: 2px; }
          .sw-stat-l { font-size: 7pt; }
          .sw-stat-v, .sw-mini { font-size: 10pt; }
          .sw-mini { padding: 0 5px; }
          .sw-mini small { font-size: 6.5pt; }
          .sw-pubs { margin-bottom: 7px; font-size: 7.5pt; }
          .sw-pubs-label { font-size: 6.8pt; min-width: 0; }
          .sw-pub-chip { font-size: 7.2pt; padding: 1px 3px 1px 6px; }
          .sw-pub-chip em { font-size: 6.8pt; }
          .cell-link { border-bottom: none; }
          .sortable thead th::after { content: none; }
          .section-title::before { height: 12px; }
          #software .data-table { font-size: 7.4pt; line-height: 1.25; }
          /* The screen may scroll a wide table sideways, paper cannot. */
          .table-wrap { overflow: visible; }
          .sw-table { min-width: 0; }
          .sw-col-idx { width: 26px; }
          .sw-table .pill { font-size: 6.6pt; padding: 1px 5px; white-space: normal; }
          .sw-table td code { font-size: 6.6pt; padding: 1px 3px; }
          .sw-col-ver { width: 15%; }
          .sw-col-scope { width: 9%; }
          #software .data-table th, #software .data-table td { padding: 2.5px 5px; }
          .kv-table th { width: 180px; }
          .report-footer { break-inside: avoid; page-break-inside: avoid; padding: 6px 0 0; font-size: 8pt; }
          .report-footer p { margin: 2px 0; }
        }
        """;


    private const string EmbeddedJs = """
        (function () {
          // Scrollspy via IntersectionObserver
          const links = Array.from(document.querySelectorAll('.nav-link'));
          const sections = links.map(l => document.getElementById(l.dataset.section)).filter(Boolean);
          if ('IntersectionObserver' in window && sections.length) {
            const obs = new IntersectionObserver((entries) => {
              entries.forEach(entry => {
                if (entry.isIntersecting) {
                  links.forEach(l => l.classList.toggle('active', l.dataset.section === entry.target.id));
                }
              });
            }, { rootMargin: '-120px 0px -65% 0px', threshold: 0.05 });
            sections.forEach(s => obs.observe(s));
          }

          // Print button wired cleanly via event listener (CSP hash-compatible, zero inline onclick)
          const btnPrint = document.getElementById('btnPrintReport');
          if (btnPrint) btnPrint.addEventListener('click', () => window.print());

          // Unified table visibility state so global search, findings severity filter, and software filters compose cleanly
          let globalQuery = '';
          let activeFindingSev = 'all';
          const sw = { scope: 'all', arch: 'all', cat: 'all', pub: 'all', ver: 'all' };
          let swQuery = '';
          let swRender = null;

          const syncRowVisibility = (tr) => {
            const text = tr.textContent.toLowerCase();
            if (globalQuery && !text.includes(globalQuery)) {
              tr.style.display = 'none';
              return;
            }
            const table = tr.closest('table');
            if (table && table.id === 'findingsTable') {
              const sevOk = activeFindingSev === 'all' || tr.dataset.severity === activeFindingSev;
              tr.style.display = sevOk ? '' : 'none';
              return;
            }
            if (table && table.id === 'softwareTable') {
              const d = tr.dataset;
              const ok = (sw.scope === 'all' || d.scope === sw.scope)
                && (sw.arch === 'all' || d.arch === sw.arch)
                && (sw.cat === 'all' || d.category === sw.cat)
                && (sw.pub === 'all' || d.publisher === sw.pub)
                && (sw.ver === 'all' || d.hasver === sw.ver)
                && (!swQuery || text.includes(swQuery));
              tr.style.display = ok ? '' : 'none';
              return;
            }
            tr.style.display = '';
          };

          const applyAllFilters = () => {
            document.querySelectorAll('.data-table tbody tr').forEach(syncRowVisibility);
          };

          // Severity filter for findings table
          const filterBtns = document.querySelectorAll('#findings .filter-btn');
          const findingRows = document.querySelectorAll('#findingsTable tbody tr');
          filterBtns.forEach(btn => {
            btn.addEventListener('click', () => {
              filterBtns.forEach(b => b.classList.remove('active'));
              btn.classList.add('active');
              activeFindingSev = btn.dataset.sev || 'all';
              findingRows.forEach(syncRowVisibility);
            });
          });

          // Global table search
          const search = document.getElementById('globalSearch');
          if (search) {
            search.addEventListener('input', () => {
              globalQuery = search.value.trim().toLowerCase();
              applyAllFilters();
              if (swRender) swRender();
            });
          }

          // Installed software: one filter state shared by summary cards, chips, table cells, toolbar and search
          const swSection = document.getElementById('software');
          const swLabels = document.getElementById('swFilterState');
          const swRows = Array.from(document.querySelectorAll('#softwareTable tbody tr'));
          if (swSection && swLabels && swRows.length) {
            const L = swLabels.dataset;
            const swSearch = document.getElementById('softwareSearch');
            const swCategory = document.getElementById('softwareCategory');
            const swCount = document.getElementById('swCount');
            const swTags = document.getElementById('swTags');
            const swClear = document.getElementById('swClear');
            const swHint = document.getElementById('swHint');
            const swEmpty = document.getElementById('swEmpty');
            const pubChips = document.getElementById('swPublisherChips');
            const moreBtn = swSection.querySelector('.sw-more');
            const fmt = (t, a, b) => (t || '').replace('{0}', a).replace('{1}', b);
            const setOn = (el, on) => {
              el.classList.toggle('on', on);
              if (el.hasAttribute('aria-pressed')) el.setAttribute('aria-pressed', on ? 'true' : 'false');
            };
            const pubLabel = (key) => {
              const chip = Array.from(swSection.querySelectorAll('.sw-pub-chip')).find(c => c.dataset.swPub === key);
              return chip && chip.firstChild ? chip.firstChild.textContent.trim() : key;
            };
            const catLabel = (key) => {
              const chip = Array.from(swSection.querySelectorAll('.sw-chip-cat')).find(c => c.dataset.swCat === key);
              return chip && chip.firstChild ? chip.firstChild.textContent.trim() : key;
            };
            const setPubsExpanded = (open) => {
              if (!pubChips) return;
              pubChips.classList.toggle('expanded', open);
              if (moreBtn) {
                moreBtn.setAttribute('aria-expanded', open ? 'true' : 'false');
                moreBtn.textContent = open ? L.lFewer : fmt(L.lMore, moreBtn.dataset.extra, '');
              }
            };
            const addTag = (label, value, clear) => {
              const b = document.createElement('button');
              b.type = 'button';
              b.className = 'sw-tag';
              b.textContent = label + ': ' + value + '  ×';
              b.addEventListener('click', () => { clear(); render(); });
              swTags.appendChild(b);
            };
            const render = () => {
              swRows.forEach(syncRowVisibility);
              const visible = swRows.filter(r => r.style.display !== 'none').length;
              if (swCount) swCount.textContent = fmt(L.lShowing, visible, swRows.length);
              if (swEmpty) swEmpty.hidden = visible !== 0;
              swSection.querySelectorAll('[data-sw-cat]').forEach(el => setOn(el, sw.cat === el.dataset.swCat));
              swSection.querySelectorAll('[data-sw-pub]').forEach(el => setOn(el, sw.pub === el.dataset.swPub));
              swSection.querySelectorAll('[data-sw-arch]').forEach(el => setOn(el, sw.arch === el.dataset.swArch));
              swSection.querySelectorAll('[data-sw-ver]').forEach(el => setOn(el, sw.ver === el.dataset.swVer));
              swSection.querySelectorAll('.sw-arch-btn').forEach(b => b.classList.toggle('active', (b.dataset.arch || 'all') === sw.arch));
              swSection.querySelectorAll('.sw-filter-btn').forEach(b => b.classList.toggle('active', (b.dataset.scope || 'all') === sw.scope));
              if (swCategory) swCategory.value = Array.from(swCategory.options).some(o => o.value === sw.cat) ? sw.cat : 'all';
              if (swTags) {
                swTags.replaceChildren();
                if (sw.cat !== 'all') addTag(L.lCategory, catLabel(sw.cat), () => { sw.cat = 'all'; });
                if (sw.pub !== 'all') addTag(L.lPublisher, pubLabel(sw.pub), () => { sw.pub = 'all'; });
                if (sw.arch !== 'all') addTag(L.lArch, sw.arch, () => { sw.arch = 'all'; });
                if (sw.scope !== 'all') addTag(L.lScope, sw.scope === 'user' ? L.lScopeUser : L.lScopeSystem, () => { sw.scope = 'all'; });
                if (sw.ver !== 'all') addTag(L.lVersion, sw.ver === 'yes' ? L.lVerYes : L.lVerNo, () => { sw.ver = 'all'; });
                if (swQuery) addTag(L.lSearch, '“' + swQuery + '”', () => { swQuery = ''; if (swSearch) swSearch.value = ''; });
                const any = swTags.childElementCount > 0;
                if (swClear) swClear.hidden = !any;
                if (swHint) swHint.hidden = any;
              }
            };
            swRender = render;
            const toggle = (key, value) => { sw[key] = sw[key] === value ? 'all' : value; render(); };
            const reset = () => {
              Object.keys(sw).forEach(k => { sw[k] = 'all'; });
              swQuery = '';
              if (swSearch) swSearch.value = '';
              render();
            };

            swSection.addEventListener('click', (ev) => {
              const el = ev.target.closest('button');
              if (!el || !swSection.contains(el)) return;
              const d = el.dataset;
              if (d.swReset) reset();
              else if (d.swAction === 'pubs') setPubsExpanded(!(pubChips && pubChips.classList.contains('expanded')));
              else if (d.swCat !== undefined) toggle('cat', d.swCat);
              else if (d.swPub !== undefined) toggle('pub', d.swPub);
              else if (d.swArch !== undefined) toggle('arch', d.swArch);
              else if (d.swVer !== undefined) toggle('ver', d.swVer);
              else if (el.classList.contains('sw-arch-btn')) { sw.arch = d.arch || 'all'; render(); }
              else if (el.classList.contains('sw-filter-btn')) { sw.scope = d.scope || 'all'; render(); }
            });
            if (swSearch) swSearch.addEventListener('input', () => { swQuery = swSearch.value.trim().toLowerCase(); render(); });
            if (swCategory) swCategory.addEventListener('change', () => { sw.cat = swCategory.value || 'all'; render(); });
            render();
          }

          // Simple column sort on .sortable tables (scoped per-table via th.cellIndex)
          document.querySelectorAll('table.sortable thead th').forEach((th) => {
            let asc = true;
            th.addEventListener('click', () => {
              const colIdx = th.cellIndex;
              const tbody = th.closest('table').querySelector('tbody');
              if (!tbody || colIdx < 0) return;
              const rows = Array.from(tbody.querySelectorAll('tr'));
              rows.sort((a, b) => {
                const ta = (a.children[colIdx]?.textContent || '').trim();
                const tb = (b.children[colIdx]?.textContent || '').trim();
                return asc ? ta.localeCompare(tb, undefined, { numeric: true }) : tb.localeCompare(ta, undefined, { numeric: true });
              });
              asc = !asc;
              rows.forEach(r => tbody.appendChild(r));
            });
          });
        })();
        """;
}
