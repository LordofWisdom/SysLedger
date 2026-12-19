using System.Globalization;
using System.Text;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.Reporting;

public sealed partial class HtmlReportGenerator
{
    /// <summary>
    /// Builds an executive, print-optimized single A4 page summary report designed strictly to fit on 1 page
    /// without overflow, clipped text, or excessive whitespace. Always uses Light Mode print palette
    /// and a zero-script Content-Security-Policy.
    /// </summary>
    public string BuildOnePageSummaryHtml(FullDeviceReport report, ILocalizer loc)
    {
        CoreInventoryData c = report.Core;
        SecuritySummary s = c.Security;
        string langAttr = report.LanguageCode.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en" : "tr";
        bool isTr = langAttr == "tr";
        string e(string? v) => SafeTextEncoder.HtmlEncode(string.IsNullOrWhiteSpace(v) ? loc.Get("common.unverified") : v);
        string eOpt(string? v) => SafeTextEncoder.HtmlEncode(string.IsNullOrWhiteSpace(v) ? loc.Get("common.unavailable") : v);

        string logoUri = EmbeddedLogoDataUri.Value;
        string logoMarkup = !string.IsNullOrEmpty(logoUri)
            ? $"<img src=\"{logoUri}\" alt=\"\" width=\"38\" height=\"38\" class=\"op-logo\"/>"
            : "<div class=\"op-logo-fallback\">IT</div>";

        NetworkAdapterInfo? primaryNet = c.NetworkAdapters.FirstOrDefault();
        string primaryIpv4 = primaryNet is null
            ? loc.Get("common.disconnected")
            : (primaryNet.IpAddresses.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .FirstOrDefault(x => x.Contains('.')) ?? primaryNet.IpAddresses);

        string cpuCoresText = isTr
            ? $"{c.CpuCores} Çekirdek / {c.CpuLogicalProcessors} İş Parçacığı"
            : $"{c.CpuCores} Cores / {c.CpuLogicalProcessors} Threads";

        string ramSub = c.FreeRamGb.HasValue
            ? (isTr ? $"Boş: {c.FreeRamGb:0.#} GB" : $"Free: {c.FreeRamGb:0.#} GB")
            : string.Empty;

        string ramModuleCompact = c.RamModules.Count > 0
            ? $"{c.RamModules.Count}x {c.RamModules[0].CapacityGb:0.#} GB {c.RamModules[0].MemoryType} {(c.RamModules[0].ConfiguredSpeedMhz > 0 ? c.RamModules[0].ConfiguredSpeedMhz : c.RamModules[0].SpeedMhz)} MHz".Trim()
            : c.RamModulesSummary;

        GpuInfo? primaryGpu = c.Gpus.FirstOrDefault();
        string gpuCompact = primaryGpu is not null
            ? $"{primaryGpu.Name}" + (primaryGpu.VramGb.HasValue ? $" ({primaryGpu.VramGb:0.#} GB)" : string.Empty)
            : c.GpuSummary;
        string gpuDriver = primaryGpu is not null && !string.IsNullOrWhiteSpace(primaryGpu.DriverVersion)
            ? primaryGpu.DriverVersion
            : loc.Get("common.unavailable");

        string volumesCompact;
        if (c.LogicalDisks.Count > 0)
        {
            const int maxOnePageVolumes = 6;
            List<string> volParts = c.LogicalDisks
                .Take(maxOnePageVolumes)
                .Select(v =>
                {
                    string freeStr = v.FreeGb >= 100 ? $"{Math.Round(v.FreeGb):0}" : $"{v.FreeGb:0.#}";
                    string totalStr = v.TotalGb >= 100 ? $"{Math.Round(v.TotalGb):0}" : $"{v.TotalGb:0.#}";
                    return $"{v.DriveLetter} {freeStr}/{totalStr} GB";
                })
                .ToList();
            if (c.LogicalDisks.Count > maxOnePageVolumes)
            {
                volParts.Add($"+{c.LogicalDisks.Count - maxOnePageVolumes}");
            }
            volumesCompact = string.Join(" · ", volParts);
        }
        else
        {
            volumesCompact = c.SystemDriveSummary;
        }

        // Format compact storage list so 4-6 physical disks remain readable inside the single-page card
        string storageCompact;
        if (c.PhysicalDisks.Count > 3)
        {
            List<string> diskParts = c.PhysicalDisks
                .Take(6)
                .Select(d =>
                {
                    string cap = d.SizeGb >= 100 ? $"{Math.Round(d.SizeGb):0} GB" : $"{d.SizeGb:0.#} GB";
                    string osTag = d.IsSystemDisk ? " [C:]" : string.Empty;
                    return $"{d.Model}{osTag} ({cap}, {d.MediaType})";
                })
                .ToList();
            if (c.PhysicalDisks.Count > 6)
            {
                diskParts.Add($"+{c.PhysicalDisks.Count - 6}");
            }
            storageCompact = string.Join(" · ", diskParts);
        }
        else
        {
            storageCompact = c.StorageSummary;
        }

        // Compact C: drive headline for the top KPI card so it never truncates with ellipsis
        LogicalDiskInfo? cVol = c.LogicalDisks.FirstOrDefault(v => v.DriveLetter.Equals("C:", StringComparison.OrdinalIgnoreCase));
        string cDriveKpiValue = cVol is not null
            ? (isTr
                ? $"{cVol.FreeGb:0.#} / {cVol.TotalGb:0.#} GB (%{cVol.FreePercent:0.#} boş)"
                : $"{cVol.FreeGb:0.#} / {cVol.TotalGb:0.#} GB ({cVol.FreePercent:0.#}% free)")
            : c.SystemDriveSummary;

        // Compact CPU headline (strip verbose "(R)" / "(TM)" / "CPU @" suffixes in KPI card only)
        string cpuKpiValue = string.IsNullOrWhiteSpace(c.CpuName)
            ? loc.Get("common.unavailable")
            : c.CpuName
                .Replace("(R)", string.Empty, StringComparison.OrdinalIgnoreCase)
                .Replace("(TM)", string.Empty, StringComparison.OrdinalIgnoreCase)
                .Replace(" CPU @", " @", StringComparison.OrdinalIgnoreCase)
                .Trim();

        string SecPill(string text, bool? ok)
        {
            string cls = ok == true ? "op-pill-ok" : ok == false ? "op-pill-warn" : "op-pill-muted";
            return $"<span class=\"op-pill {cls}\">{SafeTextEncoder.HtmlEncode(string.IsNullOrWhiteSpace(text) ? loc.Get("common.unavailable") : text)}</span>";
        }

        string title = loc.Get("report.onePageTitle");
        string condTitle = isTr ? "Fiziksel Durum:" : "Physical Condition:";
        string condGood = isTr ? "İyi" : "Good";
        string condWear = isTr ? "Hafif İz" : "Minor Wear";
        string condDmg = isTr ? "Hasarlı" : "Damaged";
        string noteLbl = isTr ? "Teknisyen Notu:" : "Technician Notes:";
        string techLbl = isTr ? "Teknisyen Adı:" : "Technician Name:";
        string sigLbl = isTr ? "İmza:" : "Signature:";
        string dateLbl = isTr ? "Tarih:" : "Date:";
        string maskedTag = report.IsMasked
            ? $" · {(isTr ? "Maskeli" : "Masked")}"
            : string.Empty;

        var sb = new StringBuilder(12288);
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine($"<html lang=\"{langAttr}\">");
        sb.AppendLine("<head>");
        sb.AppendLine("<meta charset=\"UTF-8\">");
        sb.AppendLine("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; img-src data:; style-src 'unsafe-inline';\">");
        sb.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1.0\">");
        sb.AppendLine($"<title>{e(title)} — {e(report.ComputerName)}</title>");
        sb.AppendLine("<style>");
        sb.AppendLine(OnePageEmbeddedCss);
        sb.AppendLine("</style>");
        sb.AppendLine("</head>");
        sb.AppendLine("<body>");
        sb.AppendLine("<div class=\"sheet\">");

        // Header Banner
        sb.AppendLine("  <header class=\"op-header\">");
        sb.AppendLine("    <div class=\"op-brand\">");
        sb.AppendLine($"      {logoMarkup}");
        sb.AppendLine("      <div>");
        sb.AppendLine($"        <h1>{e(title)}</h1>");
        sb.AppendLine($"        <div class=\"op-sub\">{e(loc.Get("app.fullTitle"))} · v{e(report.AppVersion)} · {e(loc.Get("common.readOnlyShort"))}{SafeTextEncoder.HtmlEncode(maskedTag)}</div>");
        sb.AppendLine("      </div>");
        sb.AppendLine("    </div>");
        sb.AppendLine("    <div class=\"op-meta\">");
        sb.AppendLine($"      <div class=\"op-host\">{e(c.ComputerName)} <span class=\"op-badge\">{e(c.DeviceType)}</span></div>");
        sb.AppendLine($"      <div class=\"op-date\">{report.GeneratedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} · {(report.IsAdministrator ? e(loc.Get("common.adminShort")) : e(loc.Get("common.standardUserShort")))}</div>");
        sb.AppendLine("    </div>");
        sb.AppendLine("  </header>");

        // 4 Top KPI Strip
        sb.AppendLine("  <section class=\"op-kpis\">");
        sb.AppendLine($"    <div class=\"op-kpi\"><div class=\"op-kpi-l\">{e(loc.Get("field.os"))}</div><div class=\"op-kpi-v\">{eOpt(c.OsCaption)}</div><div class=\"op-kpi-s\">{eOpt(c.OsDisplayVersion)} · Build {eOpt(c.OsBuildNumber)}</div></div>");
        sb.AppendLine($"    <div class=\"op-kpi\"><div class=\"op-kpi-l\">{e(loc.Get("field.cpu"))}</div><div class=\"op-kpi-v\">{SafeTextEncoder.HtmlEncode(cpuKpiValue)}</div><div class=\"op-kpi-s\">{SafeTextEncoder.HtmlEncode(cpuCoresText)}</div></div>");
        sb.AppendLine($"    <div class=\"op-kpi\"><div class=\"op-kpi-l\">{e(loc.Get("field.ramTotal"))}</div><div class=\"op-kpi-v\">{eOpt(c.RamTotalSummary)}</div><div class=\"op-kpi-s\">{SafeTextEncoder.HtmlEncode(ramSub)}</div></div>");
        sb.AppendLine($"    <div class=\"op-kpi\"><div class=\"op-kpi-l\">{e(loc.Get("field.systemDrive"))}</div><div class=\"op-kpi-v\">{SafeTextEncoder.HtmlEncode(cDriveKpiValue)}</div><div class=\"op-kpi-s\">{c.PhysicalDisks.Count} {(isTr ? "fiziksel disk" : "physical disk(s)")}</div></div>");
        sb.AppendLine("  </section>");

        // 2-Column 6-Card Grid
        sb.AppendLine("  <main class=\"op-grid\">");

        // Card 1: Device Identity
        sb.AppendLine("    <section class=\"op-card\">");
        sb.AppendLine($"      <h2>{e(loc.Get("nav.section.device"))}</h2>");
        sb.AppendLine("      <table class=\"op-tbl\">");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.manufacturerModel"))}</th><td>{e(c.ManufacturerModel)}</td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.serialNumber"))}</th><td><code>{e(c.SerialNumber)}</code></td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.systemUuid"))}</th><td><code>{e(c.SystemUuid)}</code></td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.motherboard"))}</th><td>{e(c.Motherboard)}</td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.bios"))}</th><td>{e(c.BiosSummary)}</td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.activeUser"))}</th><td>{e(c.ActiveUser)}</td></tr>");
        if (report.Handover is { HasAnyValue: true } h)
        {
            string handoverCompact = string.Join(" · ", new[]
            {
                h.OrganizationName,
                h.Department,
                string.IsNullOrWhiteSpace(h.AssetTag) ? string.Empty : $"{loc.Get("handover.assetTag")}: {h.AssetTag}",
                h.AssignedTo
            }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (!string.IsNullOrWhiteSpace(handoverCompact))
            {
                sb.AppendLine($"        <tr><th>{e(loc.Get("handover.label"))}</th><td>{SafeTextEncoder.HtmlEncode(handoverCompact)}</td></tr>");
            }
        }
        sb.AppendLine("      </table>");
        sb.AppendLine("    </section>");

        // Card 2: Operating System & Session
        sb.AppendLine("    <section class=\"op-card\">");
        sb.AppendLine($"      <h2>{e(loc.Get("nav.section.os"))}</h2>");
        sb.AppendLine("      <table class=\"op-tbl\">");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.os"))}</th><td>{eOpt(c.OsCaption)} ({eOpt(c.OsArchitecture)})</td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.license"))}</th><td>{eOpt(s.LicenseText)}</td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.joinStatus"))}</th><td>{eOpt(s.JoinStatusText)}</td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.osInstallDate"))}</th><td>{eOpt(c.OsInstallDate)}</td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.lastBoot"))}</th><td>{eOpt(c.LastBootText)}</td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.uptime"))}</th><td>{eOpt(c.UptimeText)}</td></tr>");
        if (c.InstalledSoftware.Count > 0)
        {
            sb.AppendLine($"        <tr><th>{e(loc.Get("nav.section.software"))}</th><td>{c.InstalledSoftware.Count}</td></tr>");
        }
        sb.AppendLine("      </table>");
        sb.AppendLine("    </section>");

        // Card 3: Compute, Memory & GPU
        sb.AppendLine("    <section class=\"op-card\">");
        sb.AppendLine($"      <h2>{e(loc.Get("nav.section.hardware"))}</h2>");
        sb.AppendLine("      <table class=\"op-tbl\">");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.cpu"))}</th><td>{eOpt(c.CpuName)}</td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.ramModules"))}</th><td>{SafeTextEncoder.HtmlEncode(ramModuleCompact)}</td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.gpu"))}</th><td>{SafeTextEncoder.HtmlEncode(gpuCompact)}</td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("hw.col.driver"))}</th><td><code>{SafeTextEncoder.HtmlEncode(gpuDriver)}</code></td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.monitors"))}</th><td>{eOpt(c.MonitorsSummary)}</td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.resolution"))}</th><td>{eOpt(c.ResolutionSummary)}</td></tr>");
        sb.AppendLine("      </table>");
        sb.AppendLine("    </section>");

        // Card 4: Storage & Battery
        sb.AppendLine("    <section class=\"op-card\">");
        sb.AppendLine($"      <h2>{e(loc.Get("field.storage"))} &amp; {e(loc.Get("field.battery"))}</h2>");
        sb.AppendLine("      <table class=\"op-tbl\">");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.storage"))}</th><td>{eOpt(storageCompact)}</td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("hw.volumesTitle"))}</th><td>{SafeTextEncoder.HtmlEncode(volumesCompact)}</td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.battery"))}</th><td>{eOpt(c.BatterySummary)}</td></tr>");
        if (c.PhysicalDisks.Count > 0)
        {
            PhysicalDiskInfo primaryDisk = c.PhysicalDisks.FirstOrDefault(d => d.IsSystemDisk) ?? c.PhysicalDisks[0];
            string diskSerialLabel = (c.PhysicalDisks.Count > 1 && primaryDisk.IsSystemDisk)
                ? loc.Get("hw.systemDiskSerial")
                : loc.Get("hw.col.serial");
            string diskHealthSummary;
            if (c.PhysicalDisks.Count > 1)
            {
                int healthyCount = c.PhysicalDisks.Count(d =>
                    d.HealthStatus.Equals("Healthy", StringComparison.OrdinalIgnoreCase) ||
                    d.HealthStatus.Equals("OK", StringComparison.OrdinalIgnoreCase));
                int unhealthyCount = c.PhysicalDisks.Count(d =>
                    d.HealthStatus.Equals("Unhealthy", StringComparison.OrdinalIgnoreCase) ||
                    d.HealthStatus.Equals("Warning", StringComparison.OrdinalIgnoreCase));
                diskHealthSummary = unhealthyCount > 0
                    ? $"{loc.Get("common.warning")} ({healthyCount}/{c.PhysicalDisks.Count} {loc.Get("common.healthy")})"
                    : healthyCount > 0
                        ? $"{loc.Get("common.healthy")} ({healthyCount}/{c.PhysicalDisks.Count})"
                        : loc.Get("common.unverified");
            }
            else
            {
                diskHealthSummary = LocalizeDiskHealth(primaryDisk.HealthStatus, loc);
            }

            sb.AppendLine($"        <tr><th>{e(diskSerialLabel)}</th><td><code>{eOpt(primaryDisk.SerialNumber)}</code></td></tr>");
            sb.AppendLine($"        <tr><th>{e(loc.Get("hw.col.storageHealth"))}</th><td>{SafeTextEncoder.HtmlEncode(diskHealthSummary)}</td></tr>");
        }
        sb.AppendLine("      </table>");
        sb.AppendLine("    </section>");

        // Card 5: Network
        sb.AppendLine("    <section class=\"op-card\">");
        sb.AppendLine($"      <h2>{e(loc.Get("nav.section.network"))}</h2>");
        sb.AppendLine("      <table class=\"op-tbl\">");
        sb.AppendLine($"        <tr><th>{e(loc.Get("net.col.adapter"))}</th><td>{eOpt(primaryNet?.Description)}</td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("net.col.ip"))}</th><td><code>{SafeTextEncoder.HtmlEncode(primaryIpv4)}</code></td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("net.col.mac"))}</th><td><code>{eOpt(primaryNet?.MacAddress)}</code></td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("net.col.gateway"))}</th><td><code>{eOpt(primaryNet?.DefaultGateway)}</code></td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("net.col.dns"))}</th><td><code>{eOpt(primaryNet?.DnsServers)}</code></td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("net.col.linkSpeed"))}</th><td>{eOpt(primaryNet?.LinkSpeed)}</td></tr>");
        sb.AppendLine("      </table>");
        sb.AppendLine("    </section>");

        // Card 6: Security Posture
        sb.AppendLine("    <section class=\"op-card\">");
        sb.AppendLine($"      <h2>{e(loc.Get("nav.section.security"))}</h2>");
        sb.AppendLine("      <table class=\"op-tbl\">");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.secureBoot"))}</th><td>{SecPill(s.SecureBootText, s.SecureBootEnabled)}</td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.tpm"))}</th><td>{SecPill(s.TpmText, s.TpmReady ?? (s.TpmPresent == false ? false : (bool?)null))}</td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.bitlocker"))}</th><td>{SecPill(s.BitLockerText, s.BitLockerProtected)}</td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.antivirus"))}</th><td>{SecPill(s.AntivirusText, s.AntivirusActive)}</td></tr>");
        sb.AppendLine($"        <tr><th>{e(loc.Get("field.hardwareBuildType"))}</th><td>{eOpt(c.HardwareBuildType)}</td></tr>");
        sb.AppendLine("      </table>");
        sb.AppendLine("    </section>");

        sb.AppendLine("  </main>");

        // Structured Technician Physical Condition & Sign-Off Footer
        string condCode = report.Handover?.PhysicalCondition?.Trim() ?? string.Empty;
        string BoxMarkup(string targetCode) =>
            condCode.Equals(targetCode, StringComparison.OrdinalIgnoreCase)
                ? "<span class=\"op-box op-box-checked\">&#10003;</span>"
                : "<span class=\"op-box\"></span>";
        string prefilledNotes = SafeTextEncoder.HtmlEncode(report.Handover?.Notes?.Trim() ?? string.Empty);
        string prefilledTech = SafeTextEncoder.HtmlEncode(report.Handover?.TechnicianName?.Trim() ?? string.Empty);
        string prefilledDate = (!string.IsNullOrWhiteSpace(report.Handover?.TechnicianName) || !string.IsNullOrWhiteSpace(condCode))
            ? report.GeneratedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : string.Empty;

        sb.AppendLine("  <footer class=\"op-footer\">");
        sb.AppendLine("    <div class=\"op-sign-box\">");
        sb.AppendLine("      <div class=\"op-sign-row\">");
        sb.AppendLine($"        <span class=\"op-sign-lbl\">{SafeTextEncoder.HtmlEncode(condTitle)}</span>");
        sb.AppendLine($"        <span class=\"op-chk\">{BoxMarkup("Good")}{SafeTextEncoder.HtmlEncode(condGood)}</span>");
        sb.AppendLine($"        <span class=\"op-chk\">{BoxMarkup("MinorWear")}{SafeTextEncoder.HtmlEncode(condWear)}</span>");
        sb.AppendLine($"        <span class=\"op-chk\">{BoxMarkup("Damaged")}{SafeTextEncoder.HtmlEncode(condDmg)}</span>");
        sb.AppendLine($"        <span class=\"op-sign-lbl op-ml\">{SafeTextEncoder.HtmlEncode(noteLbl)}</span><span class=\"op-line op-grow\">{prefilledNotes}</span>");
        sb.AppendLine("      </div>");
        sb.AppendLine("      <div class=\"op-sign-row\">");
        sb.AppendLine($"        <span class=\"op-sign-lbl\">{SafeTextEncoder.HtmlEncode(techLbl)}</span><span class=\"op-line op-w1\"><strong>{prefilledTech}</strong></span>");
        sb.AppendLine($"        <span class=\"op-sign-lbl op-ml\">{SafeTextEncoder.HtmlEncode(sigLbl)}</span><span class=\"op-line op-w2\"></span>");
        sb.AppendLine($"        <span class=\"op-sign-lbl op-ml\">{SafeTextEncoder.HtmlEncode(dateLbl)}</span><span class=\"op-line op-w3\">{prefilledDate}</span>");
        sb.AppendLine("      </div>");
        sb.AppendLine("    </div>");
        sb.AppendLine($"    <div class=\"op-fmeta\"><span>{e(loc.Get("about.createdBy"))} · {e(loc.Get("app.fullTitle"))} v{e(report.AppVersion)}</span><span>{e(loc.Get("common.readOnlyShort"))} · 1 / 1</span></div>");
        sb.AppendLine("  </footer>");

        sb.AppendLine("</div>");
        sb.AppendLine("</body>");
        sb.AppendLine("</html>");
        return sb.ToString();
    }

    private const string OnePageEmbeddedCss = """
        @page { size: A4 portrait; margin: 9mm 10mm; }
        * { box-sizing: border-box; -webkit-print-color-adjust: exact !important; print-color-adjust: exact !important; }
        html, body { margin: 0; padding: 0; background: #F1F5F9; font-family: "Segoe UI", system-ui, Arial, sans-serif; color: #0F172A; font-size: 8.4pt; line-height: 1.3; }
        .sheet { width: 190mm; min-height: 268mm; max-height: 277mm; margin: 10px auto; background: #FFFFFF; border: 1px solid #CBD5E1; border-radius: 8px; padding: 10px 12px; display: flex; flex-direction: column; gap: 7px; overflow: hidden; }
        .op-header { background: linear-gradient(135deg, #0B1F3A, #1D4ED8); color: #FFFFFF; border-radius: 7px; padding: 8px 12px; display: flex; justify-content: space-between; align-items: center; gap: 10px; }
        .op-brand { display: flex; align-items: center; gap: 10px; }
        .op-logo { width: 38px; height: 38px; border-radius: 8px; display: block; flex-shrink: 0; }
        .op-logo-fallback { width: 36px; height: 36px; border-radius: 8px; background: rgba(255,255,255,.15); display: flex; align-items: center; justify-content: center; font-weight: 800; }
        .op-header h1 { margin: 0; font-size: 12.6pt; font-weight: 700; letter-spacing: -.01em; }
        .op-sub { font-size: 7.4pt; color: #CBD5E1; margin-top: 2px; }
        .op-meta { text-align: right; flex-shrink: 0; }
        .op-host { font-size: 11pt; font-weight: 700; }
        .op-badge { display: inline-block; background: rgba(56,189,248,.22); border: 1px solid rgba(56,189,248,.5); color: #E0F2FE; font-size: 7.2pt; font-weight: 600; padding: 1px 6px; border-radius: 999px; vertical-align: middle; margin-left: 4px; }
        .op-date { font-size: 7.4pt; color: #CBD5E1; margin-top: 2px; }
        .op-kpis { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 7px; }
        .op-kpi { min-width: 0; overflow: hidden; background: #F8FAFC; border: 1px solid #E2E8F0; border-top: 2.5px solid #1D4ED8; border-radius: 6px; padding: 6px 8px; }
        .op-kpi-l { font-size: 6.7pt; text-transform: uppercase; letter-spacing: .04em; color: #64748B; font-weight: 700; }
        .op-kpi-v { font-size: 7.8pt; font-weight: 700; color: #0F172A; margin-top: 2px; line-height: 1.25; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
        .op-kpi-s { font-size: 6.9pt; color: #475569; margin-top: 2px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
        .op-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 7px; flex: 1; min-height: 0; }
        .op-card { background: #FFFFFF; border: 1px solid #CBD5E1; border-radius: 6px; padding: 6px 8px; break-inside: avoid; overflow: hidden; }
        .op-card h2 { margin: 0 0 4px; font-size: 8.5pt; font-weight: 700; color: #0F2942; border-bottom: 1.5px solid #E2E8F0; padding-bottom: 3px; text-transform: uppercase; letter-spacing: .03em; }
        .op-tbl { width: 100%; border-collapse: collapse; font-size: 7.7pt; }
        .op-tbl th, .op-tbl td { padding: 2.6px 4px; border-bottom: 1px solid #F1F5F9; text-align: left; vertical-align: top; overflow-wrap: anywhere; word-break: break-word; }
        .op-tbl tr:last-child th, .op-tbl tr:last-child td { border-bottom: none; }
        .op-tbl th { width: 35%; color: #475569; font-weight: 600; }
        .op-tbl td { color: #0F172A; }
        code { background: #F1F5F9; padding: 1px 4px; border-radius: 3px; font-size: 7.2pt; font-family: Consolas, "Cascadia Mono", monospace; }
        .op-pill { display: inline-block; padding: 1px 6px; border-radius: 999px; font-size: 7.2pt; font-weight: 600; }
        .op-pill-ok { background: #DCFCE7; color: #166534; }
        .op-pill-warn { background: #FEF3C7; color: #92400E; }
        .op-pill-muted { background: #E2E8F0; color: #475569; }
        .op-footer { padding-top: 4px; margin-top: auto; }
        .op-sign-box { background: #F8FAFC; border: 1px solid #CBD5E1; border-radius: 6px; padding: 5px 8px; margin-bottom: 4px; display: flex; flex-direction: column; gap: 5px; }
        .op-sign-row { display: flex; align-items: baseline; gap: 6px; font-size: 7.3pt; color: #0F172A; }
        .op-sign-lbl { font-weight: 700; color: #0F2942; white-space: nowrap; }
        .op-chk { display: inline-flex; align-items: center; gap: 3px; white-space: nowrap; }
        .op-box { display: inline-flex; align-items: center; justify-content: center; width: 10px; height: 10px; border: 1px solid #475569; border-radius: 2px; background: #FFFFFF; font-size: 7.5pt; line-height: 1; font-weight: 800; color: #1D4ED8; }
        .op-box-checked { border-color: #1D4ED8; background: #EFF6FF; }
        .op-line { display: inline-block; border-bottom: 1px solid #94A3B8; min-height: 11px; padding: 0 3px; font-size: 7.1pt; color: #0F172A; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
        .op-grow { flex: 1; min-width: 60px; }
        .op-w1 { flex: 1.4; }
        .op-w2 { flex: 1.1; }
        .op-w3 { width: 64px; }
        .op-ml { margin-left: 8px; }
        .op-fmeta { display: flex; justify-content: space-between; font-size: 6.9pt; color: #64748B; border-top: 1px solid #E2E8F0; padding-top: 3px; }
        @media print {
          html, body { background: #FFFFFF; }
          .sheet { margin: 0; border: none; border-radius: 0; width: 100%; min-height: auto; max-height: 277mm; padding: 0; }
        }
        """;
}
