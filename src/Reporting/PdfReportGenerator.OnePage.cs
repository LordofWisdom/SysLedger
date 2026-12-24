using System.Globalization;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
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

        // 2. Top 4 Executive KPI Cards (at most two lines per value)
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
            gfx.DrawString(ReportTextCasing.ToUpperForLanguage(kpis[i].Label, loc.LanguageCode), fKpiLbl, new XSolidBrush(MutedColor), cx + 7, y + 11);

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

        // 3. Two-Column Balanced Card Grid (reserves dedicated bottom space for Technician Physical Condition & Sign-Off box)
        const double colGap = 10;
        double colW = (contentW - colGap) / 2.0;
        double leftX = margin;
        double rightX = margin + colW + colGap;
        const double footY = pageH - 25;
        const double signBoxH = 46;
        const double signBoxY = footY - signBoxH - 6;
        const double maxCardBottom = signBoxY - 8;

        DrawOnePageColumn(gfx, leftX, y, colW, BuildOnePageLeftCards(report, loc), maxCardBottom);
        DrawOnePageColumn(gfx, rightX, y, colW, BuildOnePageRightCards(report, loc), maxCardBottom);

        // 4. Technician Physical Condition & Sign-Off Block (Guaranteed on Page 1 for Win10/11 handovers)
        DrawOnePageSignOffBox(gfx, margin, signBoxY, contentW, signBoxH, report.Handover, report.GeneratedAt, loc);

        // 5. Crisp Single-Page Footer
        gfx.DrawLine(new XPen(BorderSoftColor, 0.7), margin, footY, pageW - margin, footY);
        var fFoot = new XFont(PdfFontResolver.SansFamily, 7.1, XFontStyleEx.Regular);
        string leftFoot = $"{loc.Get("common.readOnlyNotice")} · {loc.Get("about.createdBy")}";
        string pageLabel = loc.LanguageCode == "tr-TR" ? "Sayfa 1 / 1" : "Page 1 / 1";
        gfx.DrawString(WrapText(gfx, leftFoot, fFoot, contentW - 65, maxLines: 1)[0], fFoot, new XSolidBrush(MutedColor), margin, footY + 12);
        gfx.DrawString(pageLabel, fFoot, new XSolidBrush(MutedColor), new XRect(margin, footY + 3, contentW, 14), XStringFormats.CenterRight);
    }

    internal sealed record OnePageCard(string Title, List<(string Key, string Value)> Rows);

    internal static List<OnePageCard> BuildOnePageLeftCards(FullDeviceReport report, ILocalizer loc)
    {
        CoreInventoryData c = report.Core;
        var cards = new List<OnePageCard>();

        // Card L1: Device & Identity
        cards.Add(new(loc.Get("group.device"),
        [
            (loc.Get("field.manufacturerModel"), OrFallback(c.ManufacturerModel, loc.Get("common.unverified"))),
            (loc.Get("field.serialNumber"), OrFallback(c.SerialNumber, loc.Get("common.unverified"))),
            (loc.Get("field.motherboard"), OrFallback(c.Motherboard, loc.Get("common.unverified"))),
            (loc.Get("field.bios"), OrFallback(c.BiosSummary, loc.Get("common.unavailable"))),
            (loc.Get("field.activeUser"), OrDash(c.ActiveUser)),
            (loc.Get("field.systemUuid"), OrFallback(c.SystemUuid, loc.Get("common.unverified")))
        ]));

        // Card L2: Storage & Volumes
        PhysicalDiskInfo? sysDisk = c.PhysicalDisks.FirstOrDefault(d => d.IsSystemDisk) ?? c.PhysicalDisks.FirstOrDefault();
        string diskHealthAgg = BuildOnePageDiskHealthSummary(c.PhysicalDisks, loc);
        var storageRows = new List<(string K, string V)>
        {
            (loc.Get("onepage.physicalDisks"), OrDash(c.StorageSummary)),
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
        cards.Add(new(loc.Get("group.storage"), storageRows));

        // Card L3: Hardware & Graphics
        var hwRows = new List<(string K, string V)>
        {
            (loc.Get("field.gpu"), OrDash(c.GpuSummary)),
            (loc.Get("field.monitors"), OrDash(c.MonitorsSummary)),
            (loc.Get("field.resolution"), OrDash(c.ResolutionSummary)),
            (loc.Get("field.ramModules"), OrDash(RamModuleText.Compact(c, loc)))
        };
        if (c.Battery is not null)
        {
            hwRows.Add((loc.Get("field.battery"), OrDash(c.BatterySummary)));
        }
        cards.Add(new(loc.Get("group.hardware"), hwRows));
        return cards;
    }

    internal static List<OnePageCard> BuildOnePageRightCards(FullDeviceReport report, ILocalizer loc)
    {
        CoreInventoryData c = report.Core;
        var cards = new List<OnePageCard>();

        // Card R1: Security & Compliance Posture
        SecuritySummary s = c.Security;
        string secPosture = ResolveSecurityPostureText(report, loc, out _);
        cards.Add(new(loc.Get("group.osSecurity"),
        [
            (loc.Get("overview.securityStatus"), secPosture),
            (loc.Get("field.joinStatus"), OrDash(s.JoinStatusText)),
            (loc.Get("field.antivirus"), OrDash(s.AntivirusText)),
            (loc.Get("field.bitlocker"), OrDash(s.BitLockerText)),
            (loc.Get("field.secureBoot"), OrDash(s.SecureBootText)),
            (loc.Get("field.tpm"), OrDash(s.TpmText)),
            (loc.Get("field.license"), OrDash(s.LicenseText))
        ]));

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
        cards.Add(new(loc.Get("group.network"), netRows));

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
        cards.Add(new(loc.Get("group.system"), sysRows));
        return cards;
    }

    private static void DrawOnePageSignOffBox(
        XGraphics gfx,
        double x,
        double y,
        double w,
        double h,
        CorporateHandoverMetadata? handover,
        DateTimeOffset generatedAt,
        ILocalizer loc)
    {
        bool isTr = loc.LanguageCode.StartsWith("tr", StringComparison.OrdinalIgnoreCase);
        DrawRoundedRect(gfx, x, y, w, h, 6, new XSolidBrush(SurfaceAltColor), new XPen(BorderColor, 0.75));

        var fLbl = new XFont(PdfFontResolver.SansFamily, 7.1, XFontStyleEx.Bold);
        var fTxt = new XFont(PdfFontResolver.SansFamily, 7.1, XFontStyleEx.Regular);
        var fVal = new XFont(PdfFontResolver.SansFamily, 7.1, XFontStyleEx.Bold);
        var boxPen = new XPen(MutedColor, 0.8);
        var checkedPen = new XPen(AccentColor, 1.1);
        var linePen = new XPen(BorderColor, 0.8);

        string condCode = handover?.PhysicalCondition?.Trim() ?? string.Empty;

        // Row 1: Physical Condition checkboxes + Notes line
        double r1Y = y + 14;
        string condLabel = isTr ? "Fiziksel Durum:" : "Physical Condition:";
        gfx.DrawString(condLabel, fLbl, new XSolidBrush(NavyColor), x + 8, r1Y);

        double cx = x + (isTr ? 78 : 88);
        (string Code, string Label)[] states = isTr
            ? [("Good", "İyi"), ("MinorWear", "Hafif İz"), ("Damaged", "Hasarlı")]
            : [("Good", "Good"), ("MinorWear", "Minor Wear"), ("Damaged", "Damaged")];
        foreach ((string code, string st) in states)
        {
            bool isChecked = condCode.Equals(code, StringComparison.OrdinalIgnoreCase);
            if (isChecked)
            {
                gfx.DrawRectangle(checkedPen, new XSolidBrush(InfoBannerBg), cx, r1Y - 7.5, 8.5, 8.5);
                var tickPen = new XPen(AccentColor, 1.25);
                gfx.DrawLine(tickPen, cx + 1.6, r1Y - 3.2, cx + 3.5, r1Y - 1.1);
                gfx.DrawLine(tickPen, cx + 3.5, r1Y - 1.1, cx + 7.0, r1Y - 5.9);
            }
            else
            {
                gfx.DrawRectangle(boxPen, XBrushes.White, cx, r1Y - 7.5, 8.5, 8.5);
            }

            gfx.DrawString(st, isChecked ? fVal : fTxt, new XSolidBrush(isChecked ? NavyColor : TextColor), cx + 11.5, r1Y);
            cx += gfx.MeasureString(st, fTxt).Width + 22;
        }

        string noteLbl = isTr ? "Not:" : "Notes:";
        gfx.DrawString(noteLbl, fLbl, new XSolidBrush(MutedColor), cx + 4, r1Y);
        double noteLineX = cx + 4 + gfx.MeasureString(noteLbl, fLbl).Width + 5;
        if (noteLineX < x + w - 20)
        {
            double noteAvailW = (x + w - 10) - noteLineX;
            if (!string.IsNullOrWhiteSpace(handover?.Notes))
            {
                string noteText = WrapText(gfx, handover.Notes.Trim(), fTxt, noteAvailW - 2, maxLines: 1)[0];
                gfx.DrawString(noteText, fTxt, new XSolidBrush(TextColor), noteLineX + 2, r1Y - 1);
            }
            gfx.DrawLine(linePen, noteLineX, r1Y + 1, x + w - 10, r1Y + 1);
        }

        // Subtle horizontal divider
        gfx.DrawLine(new XPen(BorderSoftColor, 0.5), x + 8, y + 23, x + w - 8, y + 23);

        // Row 2: Technician Name, Signature & Date
        double r2Y = y + 36;
        string techLbl = isTr ? "Teknisyen Adı:" : "Technician Name:";
        string sigLbl = isTr ? "İmza:" : "Signature:";
        string dateLbl = isTr ? "Tarih:" : "Date:";

        double seg1End = x + w * 0.42;
        double seg2Start = seg1End + 10;
        double seg2End = x + w * 0.76;
        double seg3Start = seg2End + 10;

        gfx.DrawString(techLbl, fLbl, new XSolidBrush(NavyColor), x + 8, r2Y);
        double l1 = x + 8 + gfx.MeasureString(techLbl, fLbl).Width + 5;
        if (!string.IsNullOrWhiteSpace(handover?.TechnicianName) && seg1End - l1 > 16)
        {
            string techText = WrapText(gfx, handover.TechnicianName.Trim(), fVal, seg1End - l1 - 2, maxLines: 1)[0];
            gfx.DrawString(techText, fVal, new XSolidBrush(TextColor), l1 + 2, r2Y - 1);
        }
        gfx.DrawLine(linePen, l1, r2Y + 1, seg1End, r2Y + 1);

        gfx.DrawString(sigLbl, fLbl, new XSolidBrush(NavyColor), seg2Start, r2Y);
        double l2 = seg2Start + gfx.MeasureString(sigLbl, fLbl).Width + 5;
        gfx.DrawLine(linePen, l2, r2Y + 1, seg2End, r2Y + 1);

        gfx.DrawString(dateLbl, fLbl, new XSolidBrush(NavyColor), seg3Start, r2Y);
        double l3 = seg3Start + gfx.MeasureString(dateLbl, fLbl).Width + 5;
        if ((!string.IsNullOrWhiteSpace(handover?.TechnicianName) || !string.IsNullOrWhiteSpace(condCode)) && (x + w - 10) - l3 > 32)
        {
            string dateStr = generatedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            gfx.DrawString(dateStr, fTxt, new XSolidBrush(TextColor), l3 + 2, r2Y - 1);
        }
        gfx.DrawLine(linePen, l3, r2Y + 1, x + w - 10, r2Y + 1);
    }

    private const double CardHeaderH = 20;
    private const double CardPadX = 8;
    private const double CardKeyW = 86;
    private const double CardGap = 8;

    private static XFont CardKeyFont() => new(PdfFontResolver.SansFamily, 7.1, XFontStyleEx.Bold);
    private static XFont CardValueFont() => new(PdfFontResolver.SansFamily, 7.2, XFontStyleEx.Regular);

    private static void DrawOnePageColumn(XGraphics gfx, double x, double y, double w, List<OnePageCard> cards, double maxBottomY)
    {
        int maxLines = FitOnePageLines(gfx, w, cards, maxBottomY - y);
        foreach (OnePageCard card in cards)
        {
            y = DrawOnePageCard(gfx, x, y, w, card, maxLines, maxBottomY);
        }
    }

    /// <summary>
    /// The number of lines a value may use so that every row of the column still fits. Values are shortened (with an
    /// ellipsis) before a row would be left out.
    /// </summary>
    internal static int FitOnePageLines(XGraphics gfx, double w, List<OnePageCard> cards, double availableH)
    {
        const int most = 8;
        for (int lines = most; lines > 1; lines--)
        {
            double height = cards.Sum(card => CardHeaderH + MeasureOnePageRows(gfx, w, card.Rows, lines).Sum(r => r.Height) + 7 + CardGap);
            if (height <= availableH) return lines;
        }
        return 1;
    }

    internal static List<(List<string> KeyLines, List<string> ValLines, double Height)> MeasureOnePageRows(
        XGraphics gfx, double w, List<(string Key, string Value)> rows, int maxLines)
    {
        XFont fKey = CardKeyFont();
        XFont fVal = CardValueFont();
        double valW = w - CardPadX * 2 - CardKeyW - 6;
        return rows.Select(row =>
        {
            List<string> vLines = WrapText(gfx, string.IsNullOrWhiteSpace(row.Value) ? "—" : row.Value, fVal, valW, maxLines);
            // SL-039: a label longer than the key column wraps to a second line instead of being cut off.
            List<string> kLines = WrapText(gfx, row.Key, fKey, CardKeyW - 2, maxLines: 2);
            return (kLines, vLines, Math.Max(12.5, Math.Max(vLines.Count, kLines.Count) * 9.0 + 3.5));
        }).ToList();
    }

    private static double DrawOnePageCard(XGraphics gfx, double x, double y, double w, OnePageCard card, int maxLines, double maxBottomY)
    {
        if (y + 38 > maxBottomY) return y;

        var fTitle = new XFont(PdfFontResolver.SansFamily, 8.4, XFontStyleEx.Bold);
        XFont fKey = CardKeyFont();
        XFont fVal = CardValueFont();
        const double padX = CardPadX;
        const double headerH = CardHeaderH;
        const double keyW = CardKeyW;

        // The column was measured before; this is the last guard against running into the sign-off box.
        double availableBodyH = maxBottomY - y - headerH - 8;
        double totalBodyH = 0;
        var measured = new List<(List<string> KeyLines, List<string> ValLines, double RowH)>();
        foreach (var row in MeasureOnePageRows(gfx, w, card.Rows, maxLines))
        {
            if (totalBodyH + row.Height > availableBodyH) break;
            measured.Add(row);
            totalBodyH += row.Height;
        }

        double cardH = headerH + totalBodyH + 7;
        DrawRoundedRect(gfx, x, y, w, cardH, 6, XBrushes.White, new XPen(BorderColor, 0.7));
        DrawRoundedRect(gfx, x, y, w, headerH, 6, new XSolidBrush(SurfaceAltColor), null);
        gfx.DrawLine(new XPen(BorderSoftColor, 0.6), x, y + headerH, x + w, y + headerH);
        gfx.DrawString(card.Title, fTitle, new XSolidBrush(NavyColor), x + padX, y + 13);

        double ry = y + headerH + 4;
        for (int i = 0; i < measured.Count; i++)
        {
            (List<string> keyLines, List<string> valLines, double rh) = measured[i];
            if (i > 0)
            {
                gfx.DrawLine(new XPen(XColor.FromArgb(241, 245, 249), 0.5), x + padX, ry - 1, x + w - padX, ry - 1);
            }

            double ky = ry + 8.5;
            foreach (string kl in keyLines)
            {
                gfx.DrawString(kl, fKey, new XSolidBrush(MutedColor), x + padX, ky);
                ky += 9.0;
            }

            double vy = ry + 8.5;
            foreach (string vl in valLines)
            {
                gfx.DrawString(vl, fVal, new XSolidBrush(TextColor), x + padX + keyW + 6, vy);
                vy += 9.0;
            }
            ry += rh;
        }

        return y + cardH + CardGap;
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
