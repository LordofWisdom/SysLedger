using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Json.Serialization;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.Core.Services;

/// <summary>
/// Compares two persisted FullDeviceReport JSON snapshots to surface hardware, OS, security,
/// health score, finding, and installed software differences over time.
/// </summary>
public sealed partial class ReportDiffService
{
    private const long MaxReportBytes = 64L * 1024 * 1024;

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        RespectNullableAnnotations = true, // "core": null must be refused here, not crash a later step
        Converters = { new JsonStringEnumConverter() }
    };

    public static FullDeviceReport? TryLoadJsonReport(string jsonFilePath, SafeDiagnosticLogger? logger = null)
    {
        if (string.IsNullOrWhiteSpace(jsonFilePath) || !File.Exists(jsonFilePath))
        {
            return null;
        }

        try
        {
            if (new FileInfo(jsonFilePath).Length > MaxReportBytes) return null;
            string raw = File.ReadAllText(jsonFilePath, Encoding.UTF8);
            using JsonDocument doc = JsonDocument.Parse(raw);
            if (doc.RootElement.TryGetProperty("report", out JsonElement reportEl))
            {
                return JsonSerializer.Deserialize<FullDeviceReport>(reportEl.GetRawText(), ReadOptions);
            }

            return JsonSerializer.Deserialize<FullDeviceReport>(raw, ReadOptions);
        }
        catch (Exception ex)
        {
            logger?.Error("ReportArchive", "A report file could not be read.", ex, "REPORT_JSON_UNREADABLE");
            return null;
        }
    }

    public ReportDiffResult CompareFiles(string baselineJsonPath, string currentJsonPath, ILocalizer loc)
    {
        FullDeviceReport? older = TryLoadJsonReport(baselineJsonPath)
            ?? throw new InvalidOperationException("Baseline JSON report could not be read.");
        FullDeviceReport? newer = TryLoadJsonReport(currentJsonPath)
            ?? throw new InvalidOperationException("Target JSON report could not be read.");

        // Order chronologically so older snapshot is always baseline
        if (older.GeneratedAt > newer.GeneratedAt)
        {
            (older, newer) = (newer, older);
        }

        return Compare(older, newer, loc);
    }

    public ReportDiffResult Compare(FullDeviceReport baseline, FullDeviceReport current, ILocalizer loc)
    {
        using IDisposable culture = ReportCulture.Use(loc);
        var result = new ReportDiffResult
        {
            BaselineName = string.IsNullOrWhiteSpace(baseline.Files.BaseFileName) ? baseline.ComputerName : baseline.Files.BaseFileName,
            BaselineComputer = baseline.ComputerName,
            BaselineDate = baseline.GeneratedAt,
            CurrentName = string.IsNullOrWhiteSpace(current.Files.BaseFileName) ? current.ComputerName : current.Files.BaseFileName,
            CurrentComputer = current.ComputerName,
            CurrentDate = current.GeneratedAt
        };

        string catOs = loc.Get("nav.section.os");
        string catHw = loc.Get("nav.section.hardware");
        string catSec = loc.Get("nav.section.security");
        string catNet = loc.Get("nav.section.network");
        string catHealth = loc.Get("nav.section.health");
        string catSw = loc.Get("nav.section.software");

        // 1. Device Identity, OS & Firmware
        CompareText(result, catHw, loc.Get("field.serialNumber"), baseline.Core.SerialNumber, current.Core.SerialNumber);
        CompareText(result, catOs, loc.Get("field.os"), baseline.Core.OsSummary, current.Core.OsSummary);
        CompareText(result, catOs, loc.Get("field.bios"), $"{baseline.Core.BiosVersion} ({baseline.Core.BiosReleaseDate})".Trim(), $"{current.Core.BiosVersion} ({current.Core.BiosReleaseDate})".Trim());
        CompareText(result, catOs, loc.Get("field.joinStatus"), baseline.Core.Security.JoinStatusText, current.Core.Security.JoinStatusText);
        CompareText(result, catOs, loc.Get("field.license"), baseline.Core.Security.LicenseText, current.Core.Security.LicenseText);

        // 2. Hardware & Capacity Deltas
        CompareText(result, catHw, loc.Get("field.cpu"), baseline.Core.CpuName, current.Core.CpuName);
        double baseRam = baseline.Core.InstalledRamGb > 0 ? baseline.Core.InstalledRamGb : baseline.Core.TotalRamGb;
        double currRam = current.Core.InstalledRamGb > 0 ? current.Core.InstalledRamGb : current.Core.TotalRamGb;
        if (Math.Abs(currRam - baseRam) >= 0.5)
        {
            double delta = Math.Round(currRam - baseRam, 1);
            result.RamGbDelta = delta;
            result.Items.Add(new ReportDiffItem
            {
                Category = catHw,
                Field = loc.Get("field.ramTotal"),
                BaselineValue = $"{baseRam:0.#} GB",
                CurrentValue = $"{currRam:0.#} GB",
                DeltaText = $"{(delta > 0 ? "+" : "")}{delta:0.#} GB",
                Kind = delta > 0 ? DiffChangeKind.Improved : DiffChangeKind.Regressed
            });
        }

        CompareText(result, catHw, loc.Get("field.ramModules"), baseline.Core.RamModulesSummary, current.Core.RamModulesSummary);
        CompareText(result, catHw, loc.Get("field.gpu"), baseline.Core.GpuSummary, current.Core.GpuSummary);
        CompareText(result, catHw, loc.Get("field.storage"), baseline.Core.StorageSummary, current.Core.StorageSummary);

        LogicalDiskInfo? baseC = baseline.Core.LogicalDisks.FirstOrDefault(d => d.DriveLetter.Equals("C:", StringComparison.OrdinalIgnoreCase));
        LogicalDiskInfo? currC = current.Core.LogicalDisks.FirstOrDefault(d => d.DriveLetter.Equals("C:", StringComparison.OrdinalIgnoreCase));
        if (baseC is not null && currC is not null && Math.Abs(currC.FreeGb - baseC.FreeGb) >= 1.0)
        {
            double delta = Math.Round(currC.FreeGb - baseC.FreeGb, 1);
            result.SystemDriveFreeGbDelta = delta;
            result.Items.Add(new ReportDiffItem
            {
                Category = catHw,
                Field = loc.Get("field.systemDrive"),
                BaselineValue = $"{baseC.FreeGb:0.#} GB / {baseC.TotalGb:0.#} GB",
                CurrentValue = $"{currC.FreeGb:0.#} GB / {currC.TotalGb:0.#} GB",
                DeltaText = $"{(delta > 0 ? "+" : "")}{delta:0.#} GB",
                Kind = delta > 0 ? DiffChangeKind.Improved : (currC.FreePercent < 15 ? DiffChangeKind.Regressed : DiffChangeKind.Changed)
            });
        }

        double? baseBat = baseline.Core.Battery?.HealthPercent;
        double? currBat = current.Core.Battery?.HealthPercent;
        if (baseBat.HasValue && currBat.HasValue && Math.Abs(currBat.Value - baseBat.Value) >= 0.5)
        {
            double delta = Math.Round(currBat.Value - baseBat.Value, 1);
            result.BatteryHealthDelta = delta;
            result.Items.Add(new ReportDiffItem
            {
                Category = catHw,
                Field = loc.Get("health.batteryHealth"),
                BaselineValue = $"{baseBat:0.#}%",
                CurrentValue = $"{currBat:0.#}%",
                DeltaText = $"{(delta > 0 ? "+" : "")}{delta:0.#}%",
                Kind = delta >= 0 ? DiffChangeKind.Improved : DiffChangeKind.Regressed
            });
        }

        // 3. Security Posture
        CompareSecurityBool(result, catSec, loc.Get("field.secureBoot"), baseline.Core.Security.SecureBootEnabled, baseline.Core.Security.SecureBootText, current.Core.Security.SecureBootEnabled, current.Core.Security.SecureBootText);
        CompareSecurityBool(result, catSec, loc.Get("field.bitlocker"), baseline.Core.Security.BitLockerProtected, baseline.Core.Security.BitLockerText, current.Core.Security.BitLockerProtected, current.Core.Security.BitLockerText);
        CompareSecurityBool(result, catSec, loc.Get("field.antivirus"), baseline.Core.Security.AntivirusActive, baseline.Core.Security.AntivirusText, current.Core.Security.AntivirusActive, current.Core.Security.AntivirusText);
        CompareText(result, catSec, loc.Get("field.tpm"), baseline.Core.Security.TpmText, current.Core.Security.TpmText);

        // 3b. Network Adapters Delta
        if (baseline.Core.NetworkAdapters.Count > 0 || current.Core.NetworkAdapters.Count > 0)
        {
            var baseNets = baseline.Core.NetworkAdapters
                .GroupBy(n => string.IsNullOrWhiteSpace(n.Name) ? n.Description : n.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var currNets = current.Core.NetworkAdapters
                .GroupBy(n => string.IsNullOrWhiteSpace(n.Name) ? n.Description : n.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            foreach (var kv in currNets.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (!baseNets.TryGetValue(kv.Key, out NetworkAdapterInfo? oldNet))
                {
                    result.Items.Add(new ReportDiffItem
                    {
                        Category = catNet,
                        Field = kv.Key,
                        BaselineValue = "—",
                        CurrentValue = $"{kv.Value.AdapterCategory}/{kv.Value.MediaKind} ({kv.Value.ConnectionStatus})",
                        DeltaText = loc.Get("diff.added"),
                        Kind = DiffChangeKind.Added
                    });
                }
                else
                {
                    string oldState = $"{oldNet.ConnectionStatus} · {oldNet.LinkSpeed}".Trim(' ', '·');
                    string newState = $"{kv.Value.ConnectionStatus} · {kv.Value.LinkSpeed}".Trim(' ', '·');
                    if (!string.Equals(oldState, newState, StringComparison.OrdinalIgnoreCase))
                    {
                        result.Items.Add(new ReportDiffItem
                        {
                            Category = catNet,
                            Field = kv.Key,
                            BaselineValue = string.IsNullOrWhiteSpace(oldState) ? "—" : oldState,
                            CurrentValue = string.IsNullOrWhiteSpace(newState) ? "—" : newState,
                            DeltaText = "→",
                            Kind = DiffChangeKind.Changed
                        });
                    }
                }
            }

            foreach (var kv in baseNets.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (!currNets.ContainsKey(kv.Key))
                {
                    result.Items.Add(new ReportDiffItem
                    {
                        Category = catNet,
                        Field = kv.Key,
                        BaselineValue = $"{kv.Value.AdapterCategory}/{kv.Value.MediaKind}",
                        CurrentValue = "—",
                        DeltaText = loc.Get("diff.removed"),
                        Kind = DiffChangeKind.Removed
                    });
                }
            }
        }

        // 4. Health Score, Coverage & Findings
        if (baseline.Health is not null && current.Health is not null)
        {
            int scoreDelta = current.Health.OverallScore - baseline.Health.OverallScore;
            result.HealthScoreDelta = scoreDelta;
            if (scoreDelta != 0)
            {
                result.Items.Add(new ReportDiffItem
                {
                    Category = catHealth,
                    Field = loc.Get("health.overallScore"),
                    BaselineValue = $"{baseline.Health.OverallScore}/100 ({baseline.Health.ScoreBandLabel})",
                    CurrentValue = $"{current.Health.OverallScore}/100 ({current.Health.ScoreBandLabel})",
                    DeltaText = $"{(scoreDelta > 0 ? "+" : "")}{scoreDelta}",
                    Kind = scoreDelta > 0 ? DiffChangeKind.Improved : DiffChangeKind.Regressed
                });
            }

            if (baseline.Health.DataCoveragePercent != current.Health.DataCoveragePercent)
            {
                int covDelta = current.Health.DataCoveragePercent - baseline.Health.DataCoveragePercent;
                result.Items.Add(new ReportDiffItem
                {
                    Category = catHealth,
                    Field = loc.Get("health.dataCoverage"),
                    BaselineValue = $"{baseline.Health.DataCoveragePercent}%",
                    CurrentValue = $"{current.Health.DataCoveragePercent}%",
                    DeltaText = $"{(covDelta > 0 ? "+" : "")}{covDelta}%",
                    Kind = DiffChangeKind.Changed
                });
            }

            var baseFindingIds = baseline.Health.Findings.Select(f => f.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var currFindingIds = current.Health.Findings.Select(f => f.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (HealthFinding f in current.Health.Findings.Where(f => !baseFindingIds.Contains(f.Id)))
            {
                result.Items.Add(new ReportDiffItem
                {
                    Category = catHealth,
                    Field = $"[{f.Id}] {f.Title}",
                    BaselineValue = "—",
                    CurrentValue = f.CurrentValue,
                    DeltaText = loc.Get("diff.newFinding"),
                    Kind = f.Severity >= FindingSeverity.Medium ? DiffChangeKind.Regressed : DiffChangeKind.Added
                });
            }

            foreach (HealthFinding f in baseline.Health.Findings.Where(f => !currFindingIds.Contains(f.Id)))
            {
                result.Items.Add(new ReportDiffItem
                {
                    Category = catHealth,
                    Field = $"[{f.Id}] {f.Title}",
                    BaselineValue = f.CurrentValue,
                    CurrentValue = "—",
                    DeltaText = loc.Get("diff.resolvedFinding"),
                    Kind = DiffChangeKind.Improved
                });
            }
        }

        // 5. Installed Software (only if both snapshots included software inventory)
        if (baseline.Core.InstalledSoftware.Count > 0 && current.Core.InstalledSoftware.Count > 0)
        {
            var baseSw = baseline.Core.InstalledSoftware
                .GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Version, StringComparer.OrdinalIgnoreCase);
            var currSw = current.Core.InstalledSoftware
                .GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Version, StringComparer.OrdinalIgnoreCase);

            foreach (var kv in currSw.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (!baseSw.TryGetValue(kv.Key, out string? oldVer))
                {
                    result.Items.Add(new ReportDiffItem
                    {
                        Category = catSw,
                        Field = kv.Key,
                        BaselineValue = "—",
                        CurrentValue = string.IsNullOrWhiteSpace(kv.Value) ? loc.Get("common.active") : kv.Value,
                        DeltaText = loc.Get("diff.added"),
                        Kind = DiffChangeKind.Added
                    });
                }
                else if (!string.Equals(oldVer, kv.Value, StringComparison.OrdinalIgnoreCase))
                {
                    result.Items.Add(new ReportDiffItem
                    {
                        Category = catSw,
                        Field = kv.Key,
                        BaselineValue = oldVer,
                        CurrentValue = kv.Value,
                        DeltaText = loc.Get("diff.updated"),
                        Kind = DiffChangeKind.Changed
                    });
                }
            }

            foreach (var kv in baseSw.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (!currSw.ContainsKey(kv.Key))
                {
                    result.Items.Add(new ReportDiffItem
                    {
                        Category = catSw,
                        Field = kv.Key,
                        BaselineValue = string.IsNullOrWhiteSpace(kv.Value) ? loc.Get("common.active") : kv.Value,
                        CurrentValue = "—",
                        DeltaText = loc.Get("diff.removed"),
                        Kind = DiffChangeKind.Removed
                    });
                }
            }
        }

        return result;
    }

    public static DiffAnalysisSummary BuildAnalysis(ReportDiffResult diff, ILocalizer loc)
    {
        bool isTr = loc.LanguageCode.StartsWith("tr", StringComparison.OrdinalIgnoreCase);

        if (diff.TotalDifferences == 0)
        {
            return new DiffAnalysisSummary
            {
                Trend = DiffOverallTrend.Stable,
                TrendLabel = loc.Get("diff.trend.stable"),
                Headline = loc.Get("diff.noDiff"),
                Highlights = [isTr ? "Donanım, güvenlik, sağlık ve yazılım metriklerinde kayıtlı fark saptanmadı." : "No recorded differences across hardware, security, health, or software metrics."]
            };
        }

        DiffOverallTrend trend = (diff.RegressedCount, diff.ImprovedCount) switch
        {
            (> 0, 0) => DiffOverallTrend.Regressed,
            (0, > 0) => DiffOverallTrend.Improved,
            (> 0, > 0) => DiffOverallTrend.Mixed,
            _ => DiffOverallTrend.Stable
        };

        string trendLabel = trend switch
        {
            DiffOverallTrend.Improved => loc.Get("diff.trend.improved"),
            DiffOverallTrend.Regressed => loc.Get("diff.trend.regressed"),
            DiffOverallTrend.Mixed => loc.Get("diff.trend.mixed"),
            _ => loc.Get("diff.trend.stable")
        };

        var highlights = new List<string>();
        if (diff.HealthScoreDelta.HasValue && diff.HealthScoreDelta.Value != 0)
        {
            int d = diff.HealthScoreDelta.Value;
            highlights.Add(isTr
                ? $"Genel sağlık skoru {(d > 0 ? "+" : "")}{d} puan değişti."
                : $"Overall health score changed by {(d > 0 ? "+" : "")}{d} pts.");
        }

        if (diff.SystemDriveFreeGbDelta.HasValue && Math.Abs(diff.SystemDriveFreeGbDelta.Value) >= 1.0)
        {
            double d = diff.SystemDriveFreeGbDelta.Value;
            highlights.Add(isTr
                ? $"C: boş disk alanı {(d > 0 ? "+" : "")}{d:0.#} GB değişti."
                : $"C: free disk space changed by {(d > 0 ? "+" : "")}{d:0.#} GB.");
        }

        if (diff.RamGbDelta.HasValue && Math.Abs(diff.RamGbDelta.Value) >= 0.5)
        {
            double d = diff.RamGbDelta.Value;
            highlights.Add(isTr
                ? $"Toplam RAM kapasitesi {(d > 0 ? "+" : "")}{d:0.#} GB değişti."
                : $"Total RAM capacity changed by {(d > 0 ? "+" : "")}{d:0.#} GB.");
        }

        if (diff.BatteryHealthDelta.HasValue && Math.Abs(diff.BatteryHealthDelta.Value) >= 0.5)
        {
            double d = diff.BatteryHealthDelta.Value;
            highlights.Add(isTr
                ? $"Batarya sağlığı {(d > 0 ? "+" : "")}{d:0.#}% değişti."
                : $"Battery health changed by {(d > 0 ? "+" : "")}{d:0.#}%.");
        }

        string catSec = loc.Get("nav.section.security");
        int secReg = diff.Items.Count(i => i.Category.Equals(catSec, StringComparison.OrdinalIgnoreCase) && i.Kind == DiffChangeKind.Regressed);
        int secImp = diff.Items.Count(i => i.Category.Equals(catSec, StringComparison.OrdinalIgnoreCase) && i.Kind == DiffChangeKind.Improved);
        if (secReg > 0)
        {
            highlights.Add(isTr
                ? $"Güvenlik kontrollerinde {secReg} gerileme tespit edildi — inceleme önerilir."
                : $"{secReg} security posture regression(s) detected — immediate review recommended.");
        }
        else if (secImp > 0)
        {
            highlights.Add(isTr
                ? $"Güvenlik kontrollerinde {secImp} iyileşme doğrulandı."
                : $"{secImp} security posture improvement(s) verified.");
        }

        string catSw = loc.Get("nav.section.software");
        int swAdded = diff.Items.Count(i => i.Category.Equals(catSw, StringComparison.OrdinalIgnoreCase) && i.Kind == DiffChangeKind.Added);
        int swRemoved = diff.Items.Count(i => i.Category.Equals(catSw, StringComparison.OrdinalIgnoreCase) && i.Kind == DiffChangeKind.Removed);
        int swUpdated = diff.Items.Count(i => i.Category.Equals(catSw, StringComparison.OrdinalIgnoreCase) && i.Kind == DiffChangeKind.Changed);
        if (swAdded + swRemoved + swUpdated > 0)
        {
            highlights.Add(isTr
                ? $"Yazılım değişimleri: {swAdded} yeni, {swRemoved} kaldırılan, {swUpdated} güncellenen."
                : $"Software changes: {swAdded} installed, {swRemoved} removed, {swUpdated} updated.");
        }

        if (highlights.Count == 0)
        {
            highlights.Add(isTr
                ? $"Toplam {diff.TotalDifferences} yapılandırma değişikliği kaydedildi."
                : $"{diff.TotalDifferences} configuration change(s) recorded.");
        }

        string headline = diff.RegressedCount > 0
            ? (isTr
                ? $"{diff.RegressedCount} gerileme ve {diff.ImprovedCount} iyileşme dahil toplam {diff.TotalDifferences} fark tespit edildi."
                : $"{diff.TotalDifferences} difference(s) detected including {diff.RegressedCount} regression(s) and {diff.ImprovedCount} improvement(s).")
            : (diff.ImprovedCount > 0
                ? (isTr
                    ? $"Gerileme tespit edilmedi; {diff.ImprovedCount} iyileşme dahil toplam {diff.TotalDifferences} fark var."
                    : $"No regressions detected; {diff.TotalDifferences} difference(s) including {diff.ImprovedCount} improvement(s).")
                : (isTr
                    ? $"Kritik gerileme yok; {diff.TotalDifferences} yapısal/yazılımsal değişiklik tespit edildi."
                    : $"No regressions detected; {diff.TotalDifferences} configuration/software change(s) detected."));

        return new DiffAnalysisSummary
        {
            Trend = trend,
            TrendLabel = trendLabel,
            Headline = headline,
            Highlights = highlights
        };
    }

    public static string BuildMarkdownSummary(ReportDiffResult diff, DiffAnalysisSummary analysis, ILocalizer loc)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# {loc.Get("diff.title")}");
        sb.AppendLine();
        sb.AppendLine($"- **{loc.Get("diff.baseline")}:** {diff.BaselineName} ({diff.BaselineComputer} · {diff.BaselineDate.ToLocalTime():yyyy-MM-dd HH:mm})");
        sb.AppendLine($"- **{loc.Get("diff.current")}:** {diff.CurrentName} ({diff.CurrentComputer} · {diff.CurrentDate.ToLocalTime():yyyy-MM-dd HH:mm})");
        sb.AppendLine($"- **{loc.Get("diff.analysisTitle")}:** [{analysis.TrendLabel}] {analysis.Headline}");
        sb.AppendLine();
        foreach (string h in analysis.Highlights)
        {
            sb.AppendLine($"- {h}");
        }
        sb.AppendLine();
        if (diff.Items.Count > 0)
        {
            sb.AppendLine($"| {loc.Get("diff.col.category")} | {loc.Get("diff.col.field")} | {loc.Get("diff.col.baseline")} | {loc.Get("diff.col.current")} | {loc.Get("diff.col.delta")} |");
            sb.AppendLine("|---|---|---|---|---|");
            foreach (ReportDiffItem item in diff.Items)
            {
                sb.AppendLine($"| {item.Category.Replace("|", "/")} | {item.Field.Replace("|", "/")} | {item.BaselineValue.Replace("|", "/")} | {item.CurrentValue.Replace("|", "/")} | {item.DeltaText.Replace("|", "/")} |");
            }
        }
        return sb.ToString();
    }

    /// <summary>"31,7 GB" and "31.7 GB" are the same size, written by reports in two languages.</summary>
    private static string WithDecimalPoint(string text) => DecimalCommaRegex().Replace(text, ".");

    [GeneratedRegex(@"(?<=\d),(?=\d)")]
    private static partial Regex DecimalCommaRegex();

    private static void CompareText(ReportDiffResult result, string category, string field, string? baseline, string? current)
    {
        string a = (baseline ?? string.Empty).Trim();
        string b = (current ?? string.Empty).Trim();
        if (string.Equals(WithDecimalPoint(a), WithDecimalPoint(b), StringComparison.OrdinalIgnoreCase)) return;
        if (string.IsNullOrEmpty(a) && string.IsNullOrEmpty(b)) return;

        result.Items.Add(new ReportDiffItem
        {
            Category = category,
            Field = field,
            BaselineValue = string.IsNullOrEmpty(a) ? "—" : a,
            CurrentValue = string.IsNullOrEmpty(b) ? "—" : b,
            DeltaText = "→",
            Kind = DiffChangeKind.Changed
        });
    }

    private static void CompareSecurityBool(
        ReportDiffResult result,
        string category,
        string field,
        bool? baseVal,
        string baseText,
        bool? currVal,
        string currText)
    {
        if (baseVal == currVal && string.Equals(baseText, currText, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        DiffChangeKind kind = DiffChangeKind.Changed;
        if (baseVal == false && currVal == true) kind = DiffChangeKind.Improved;
        else if (baseVal == true && currVal == false) kind = DiffChangeKind.Regressed;

        result.Items.Add(new ReportDiffItem
        {
            Category = category,
            Field = field,
            BaselineValue = string.IsNullOrWhiteSpace(baseText) ? "—" : baseText,
            CurrentValue = string.IsNullOrWhiteSpace(currText) ? "—" : currText,
            DeltaText = kind == DiffChangeKind.Improved ? "✓" : (kind == DiffChangeKind.Regressed ? "!" : "→"),
            Kind = kind
        });
    }
}
