using System.Globalization;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace ITDeviceReporting.Reporting;

public sealed partial class PdfReportGenerator
{
    /// <summary>
    /// Renders a strictly single-page A4 executive summary PDF using native PDFsharp vector primitives.
    /// Designed to never overflow onto a second page under any data length.
    /// </summary>
    private static void RenderOnePageSummary(PdfDocument doc, FullDeviceReport report, ILocalizer loc)
    {
        PdfPage page = doc.AddPage();
        page.Size = PageSize.A4;
        using XGraphics gfx = XGraphics.FromPdfPage(page);
        using XImage? logo = TryLoadLogoImage();

        const double pageW = 595.28;
        const double pageH = 841.89;
        const double margin = 24;
        const double contentW = pageW - margin * 2;
        double y = 20;

        CoreInventoryData c = report.Core;

        // 1. Navy Header Banner
        const double bannerH = 52;
        DrawRoundedRect(gfx, margin, y, contentW, bannerH, 8, new XSolidBrush(NavyColor), null);

        double tx = margin + 12;
        if (logo is not null)
        {
            DrawRoundedRect(gfx, margin + 10, y + 8, 36, 36, 6, new XSolidBrush(NavyLightColor), null);
            gfx.DrawImage(logo, margin + 13, y + 11, 30, 30);
            tx = margin + 54;
        }

        var fTitle = new XFont(PdfFontResolver.SansFamily, 13.0, XFontStyleEx.Bold);
        var fSub = new XFont(PdfFontResolver.SansFamily, 7.8, XFontStyleEx.Regular);
        var fBadge = new XFont(PdfFontResolver.SansFamily, 7.4, XFontStyleEx.Bold);

        gfx.DrawString(loc.Get("report.onePageTitle"), fTitle, XBrushes.White, tx, y + 21);
        gfx.DrawString($"{loc.Get("app.fullTitle")} · v{report.AppVersion} · {c.ComputerName}", fSub, new XSolidBrush(XColor.FromArgb(203, 213, 225)), tx, y + 36);

        string dateText = report.GeneratedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        double badgeW = gfx.MeasureString(dateText, fBadge).Width + 16;
        double bx = margin + contentW - badgeW - 10;
        DrawRoundedRect(gfx, bx, y + 16, badgeW, 20, 9, new XSolidBrush(NavyLightColor), new XPen(SkyColor, 0.75));
        gfx.DrawString(dateText, fBadge, new XSolidBrush(SkyColor), new XRect(bx, y + 16, badgeW, 20), XStringFormats.Center);

        y += bannerH + 8;

        // Optional compact handover bar
        if (report.Handover is { HasAnyValue: true } h)
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(h.OrganizationName)) parts.Add($"{loc.Get("handover.organization")}: {h.OrganizationName}");
            if (!string.IsNullOrWhiteSpace(h.Department)) parts.Add($"{loc.Get("handover.department")}: {h.Department}");
            if (!string.IsNullOrWhiteSpace(h.AssetTag)) parts.Add($"{loc.Get("handover.assetTag")}: {h.AssetTag}");
            if (!string.IsNullOrWhiteSpace(h.AssignedTo)) parts.Add($"{loc.Get("handover.assignedTo")}: {h.AssignedTo}");

            if (parts.Count > 0)
            {
                var fHandover = new XFont(PdfFontResolver.SansFamily, 7.4, XFontStyleEx.Bold);
                DrawRoundedRect(gfx, margin, y, contentW, 20, 5, new XSolidBrush(InfoBannerBg), new XPen(InfoBannerBorder, 0.7));
                string line = WrapText(gfx, string.Join("  ·  ", parts), fHandover, contentW - 14, maxLines: 1)[0];
                gfx.DrawString(line, fHandover, new XSolidBrush(InfoBannerText), margin + 7, y + 13);
                y += 26;
            }
        }

        // 2. Top 4 Executive KPI Cards (2-line crisp wrap, no ellipsis)
        const double kpiGap = 7;
        double kpiW = (contentW - kpiGap * 3) / 4.0;
        const double kpiH = 54;
        var fKpiLbl = new XFont(PdfFontResolver.SansFamily, 6.4, XFontStyleEx.Bold);
        var fKpiVal = new XFont(PdfFontResolver.SansFamily, 8.2, XFontStyleEx.Bold);
        var fKpiSub = new XFont(PdfFontResolver.SansFamily, 6.8, XFontStyleEx.Regular);

        string osShort = string.IsNullOrWhiteSpace(c.OsCaption)
            ? OrDash(c.OsSummary)
            : $"{c.OsCaption.Replace("Microsoft ", string.Empty)} {c.OsDisplayVersion}".Trim();

        (string Label, string Val, string Sub)[] kpis =
        [
            (loc.Get("field.computerName"), OrDash(c.ComputerName), $"{OrDash(c.DeviceType)} · {OrFallback(c.HardwareBuildType, loc.Get("common.unknown"))}"),
            (loc.Get("field.cpu"), OrDash(c.CpuName), $"{c.CpuCores}C / {c.CpuLogicalProcessors}T"),
            (loc.Get("field.ramTotal"), OrDash(c.RamTotalSummary), c.FreeRamGb.HasValue ? $"{c.FreeRamGb:0.#} GB {(loc.LanguageCode == "tr-TR" ? "boş" : "free")}" : OrDash(c.GpuSummary)),
            (loc.Get("field.os"), osShort, !string.IsNullOrWhiteSpace(c.OsBuildNumber) ? $"Build {c.OsBuildNumber}" : OrDash(c.OsVersion))
        ];

        for (int i = 0; i < 4; i++)
        {
            double cx = margin + i * (kpiW + kpiGap);
            DrawRoundedRect(gfx, cx, y, kpiW, kpiH, 6, new XSolidBrush(SurfaceAltColor), new XPen(BorderSoftColor, 0.7));
            gfx.DrawRectangle(new XSolidBrush(AccentColor), cx, y + 6, 2.5, kpiH - 12);
            gfx.DrawString(kpis[i].Label.ToUpperInvariant(), fKpiLbl, new XSolidBrush(MutedColor), cx + 7, y + 11);

            List<string> vLines = WrapText(gfx, kpis[i].Val, fKpiVal, kpiW - 12, maxLines: 2);
            double ty = y + 22;
            foreach (string vl in vLines)
            {
                gfx.DrawString(vl, fKpiVal, new XSolidBrush(TextColor), cx + 7, ty);
                ty += 9.8;
            }
            string subLine = WrapText(gfx, kpis[i].Sub, fKpiSub, kpiW - 12, maxLines: 1)[0];
            gfx.DrawString(subLine, fKpiSub, new XSolidBrush(MutedColor), cx + 7, y + kpiH - 6);
        }

        y += kpiH + 9;

        // 3. Two-Column Balanced Card Grid (fits cleanly above footer at y = 805)
        const double colGap = 10;
        double colW = (contentW - colGap) / 2.0;
        double leftX = margin;
        double rightX = margin + colW + colGap;
        double leftY = y;
        double rightY = y;
        const double maxCardBottom = pageH - 42;

        // --- LEFT COLUMN ---
        // Card L1: Device & Identity
        leftY = DrawOnePageCard(gfx, leftX, leftY, colW, loc.Get("group.device"),
        [
            (loc.Get("field.manufacturerModel"), OrFallback(c.ManufacturerModel, loc.Get("common.unverified"))),
            (loc.Get("field.serialNumber"), OrFallback(c.SerialNumber, loc.Get("common.unverified"))),
            (loc.Get("field.motherboard"), OrFallback(c.Motherboard, loc.Get("common.unverified"))),
            (loc.Get("field.bios"), OrFallback(c.BiosSummary, loc.Get("common.unavailable"))),
            (loc.Get("field.activeUser"), OrDash(c.ActiveUser)),
            (loc.Get("field.systemUuid"), OrFallback(c.SystemUuid, loc.Get("common.unverified")))
        ], maxCardBottom);

        // Card L2: Storage & Volumes
        PhysicalDiskInfo? sysDisk = c.PhysicalDisks.FirstOrDefault(d => d.IsSystemDisk) ?? c.PhysicalDisks.FirstOrDefault();
        string diskHealthAgg = BuildOnePageDiskHealthSummary(c.PhysicalDisks, loc);
        var storageRows = new List<(string K, string V)>
        {
            (loc.Get("hw.disksTitle"), OrDash(c.StorageSummary)),
            (loc.Get("hw.col.storageHealth"), diskHealthAgg)
        };
        if (sysDisk is not null && !string.IsNullOrWhiteSpace(sysDisk.SerialNumber))
        {
            storageRows.Add((loc.Get("hw.systemDiskSerial"), sysDisk.SerialNumber));
        }

        int volShown = Math.Min(6, c.LogicalDisks.Count);
        for (int i = 0; i < volShown; i++)
        {
            LogicalDiskInfo v = c.LogicalDisks[i];
            string label = string.IsNullOrWhiteSpace(v.VolumeName) ? v.DriveLetter : $"{v.DriveLetter} ({v.VolumeName})";
            storageRows.Add((label, $"{v.FreeGb:0.#} GB / {v.TotalGb:0.#} GB ({v.FreePercent:0.#}% {(loc.LanguageCode == "tr-TR" ? "boş" : "free")})"));
        }
        if (c.LogicalDisks.Count > 6)
        {
            storageRows.Add((loc.Get("hw.volumesTitle"), $"+{c.LogicalDisks.Count - 6} {(loc.LanguageCode == "tr-TR" ? "ek bölüm" : "more volumes")}"));
        }
        leftY = DrawOnePageCard(gfx, leftX, leftY, colW, loc.Get("field.storage"), storageRows, maxCardBottom);

        // Card L3: Hardware & Graphics
        var hwRows = new List<(string K, string V)>
        {
            (loc.Get("field.gpu"), OrDash(c.GpuSummary)),
            (loc.Get("field.monitors"), OrDash(c.MonitorsSummary)),
            (loc.Get("field.resolution"), OrDash(c.ResolutionSummary)),
            (loc.Get("field.ramModules"), OrDash(c.RamModulesSummary))
        };
        if (c.Battery is not null)
        {
            hwRows.Add((loc.Get("field.battery"), OrDash(c.BatterySummary)));
        }
        DrawOnePageCard(gfx, leftX, leftY, colW, loc.Get("group.hardware"), hwRows, maxCardBottom);

        // --- RIGHT COLUMN ---
        // Card R1: Security & Compliance Posture
        SecuritySummary s = c.Security;
        string secPosture = ResolveSecurityPostureText(report, loc, out _);
        rightY = DrawOnePageCard(gfx, rightX, rightY, colW, loc.Get("group.osSecurity"),
        [
            (loc.Get("overview.securityStatus"), secPosture),
            (loc.Get("field.joinStatus"), OrDash(s.JoinStatusText)),
            (loc.Get("field.antivirus"), OrDash(s.AntivirusText)),
            (loc.Get("field.bitlocker"), OrDash(s.BitLockerText)),
            (loc.Get("field.secureBoot"), OrDash(s.SecureBootText)),
            (loc.Get("field.tpm"), OrDash(s.TpmText)),
            (loc.Get("field.license"), OrDash(s.LicenseText))
        ], maxCardBottom);

        // Card R2: Network Summary
        var netRows = new List<(string K, string V)>();
        if (c.NetworkAdapters.Count == 0)
        {
            netRows.Add((loc.Get("nav.section.network"), loc.Get("common.disconnected")));
        }
        else
        {
            foreach (NetworkAdapterInfo n in c.NetworkAdapters.Take(2))
            {
                netRows.Add((loc.Get("net.col.adapter"), OrDash(n.Description)));
                netRows.Add(($"{loc.Get("net.col.ip")} / {loc.Get("net.col.mac")}", $"{OrDash(n.IpAddresses)}  |  {OrDash(n.MacAddress)}"));
                if (!string.IsNullOrWhiteSpace(n.DefaultGateway) || !string.IsNullOrWhiteSpace(n.DnsServers))
                {
                    netRows.Add(($"{loc.Get("net.col.gateway")} / DNS", $"{OrDash(n.DefaultGateway)}  |  {OrDash(n.DnsServers)}"));
                }
            }
            if (c.NetworkAdapters.Count > 2)
            {
                netRows.Add((loc.Get("nav.section.network"), $"+{c.NetworkAdapters.Count - 2} {(loc.LanguageCode == "tr-TR" ? "ek ağ bağdaştırıcısı" : "more adapters")}"));
            }
        }
        rightY = DrawOnePageCard(gfx, rightX, rightY, colW, loc.Get("group.network"), netRows, maxCardBottom);

        // Card R3: Operating System & Session Status
        var sysRows = new List<(string K, string V)>
        {
            (loc.Get("field.os"), OrDash(c.OsSummary)),
            (loc.Get("field.osInstallDate"), OrDash(c.OsInstallDate)),
            (loc.Get("field.lastBoot"), OrDash(c.LastBootText)),
            (loc.Get("field.uptime"), OrDash(c.UptimeText)),
            (loc.Get("component.privilege"), report.IsAdministrator ? loc.Get("home.privilegeAdmin") : loc.Get("home.privilegeStandard"))
        };
        if (report.SoftwareScanEnabled || c.InstalledSoftware.Count > 0)
        {
            sysRows.Add((loc.Get("nav.section.software"), $"{c.InstalledSoftware.Count}"));
        }
        DrawOnePageCard(gfx, rightX, rightY, colW, loc.Get("nav.section.os"), sysRows, maxCardBottom);

        // 4. Crisp Single-Page Footer
        double footY = pageH - 28;
        gfx.DrawLine(new XPen(BorderSoftColor, 0.7), margin, footY, pageW - margin, footY);
        var fFoot = new XFont(PdfFontResolver.SansFamily, 7.1, XFontStyleEx.Regular);
        string leftFoot = $"{loc.Get("common.readOnlyNotice")} · {loc.Get("about.createdBy")}";
        string pageLabel = loc.LanguageCode == "tr-TR" ? "Sayfa 1 / 1" : "Page 1 / 1";
        gfx.DrawString(WrapText(gfx, leftFoot, fFoot, contentW - 65, maxLines: 1)[0], fFoot, new XSolidBrush(MutedColor), margin, footY + 12);
        gfx.DrawString(pageLabel, fFoot, new XSolidBrush(MutedColor), new XRect(margin, footY + 3, contentW, 14), XStringFormats.CenterRight);
    }

    private static double DrawOnePageCard(
        XGraphics gfx,
        double x,
        double y,
        double w,
        string title,
        List<(string Key, string Value)> rows,
        double maxBottomY)
    {
        if (y + 38 > maxBottomY) return y;

        var fTitle = new XFont(PdfFontResolver.SansFamily, 8.4, XFontStyleEx.Bold);
        var fKey = new XFont(PdfFontResolver.SansFamily, 7.1, XFontStyleEx.Bold);
        var fVal = new XFont(PdfFontResolver.SansFamily, 7.2, XFontStyleEx.Regular);

        const double padX = 8;
        const double headerH = 20;
        double keyW = 86;
        double valW = w - padX * 2 - keyW - 6;

        // Pre-measure rows so card fits strictly within maxBottomY
        var measured = new List<(string Key, List<string> ValLines, double RowH)>();
        double totalBodyH = 0;
        double availableBodyH = maxBottomY - y - headerH - 8;

        foreach ((string k, string v) in rows)
        {
            List<string> vLines = WrapText(gfx, string.IsNullOrWhiteSpace(v) ? "—" : v, fVal, valW, maxLines: 2);
            double rh = Math.Max(12.5, vLines.Count * 9.0 + 3.5);
            if (totalBodyH + rh > availableBodyH) break;
            measured.Add((WrapText(gfx, k, fKey, keyW - 2, maxLines: 1)[0], vLines, rh));
            totalBodyH += rh;
        }

        double cardH = headerH + totalBodyH + 7;
        DrawRoundedRect(gfx, x, y, w, cardH, 6, XBrushes.White, new XPen(BorderColor, 0.7));
        DrawRoundedRect(gfx, x, y, w, headerH, 6, new XSolidBrush(SurfaceAltColor), null);
        gfx.DrawLine(new XPen(BorderSoftColor, 0.6), x, y + headerH, x + w, y + headerH);
        gfx.DrawString(title, fTitle, new XSolidBrush(NavyColor), x + padX, y + 13);

        double ry = y + headerH + 4;
        for (int i = 0; i < measured.Count; i++)
        {
            (string keyText, List<string> valLines, double rh) = measured[i];
            if (i > 0)
            {
                gfx.DrawLine(new XPen(XColor.FromArgb(241, 245, 249), 0.5), x + padX, ry - 1, x + w - padX, ry - 1);
            }

            gfx.DrawString(keyText, fKey, new XSolidBrush(MutedColor), x + padX, ry + 8.5);
            double vy = ry + 8.5;
            foreach (string vl in valLines)
            {
                gfx.DrawString(vl, fVal, new XSolidBrush(TextColor), x + padX + keyW + 6, vy);
                vy += 9.0;
            }
            ry += rh;
        }

        return y + cardH + 8;
    }

    private static string BuildOnePageDiskHealthSummary(List<PhysicalDiskInfo> disks, ILocalizer loc)
    {
        if (disks.Count == 0) return loc.Get("common.unavailable");
        int healthy = disks.Count(d => d.HealthStatus.Equals("Healthy", StringComparison.OrdinalIgnoreCase) || d.HealthStatus.Equals("OK", StringComparison.OrdinalIgnoreCase));
        int unhealthy = disks.Count(d => d.HealthStatus.Equals("Unhealthy", StringComparison.OrdinalIgnoreCase) || d.HealthStatus.Equals("Warning", StringComparison.OrdinalIgnoreCase));
        if (unhealthy > 0) return $"{loc.Get("common.warning")} ({healthy}/{disks.Count} {loc.Get("common.healthy")})";
        if (healthy == disks.Count) return $"{loc.Get("common.healthy")} ({healthy}/{disks.Count})";
        if (healthy == 0) return loc.Get("common.unverified");
        return $"{healthy}/{disks.Count} {loc.Get("common.healthy")}";
    }
}
