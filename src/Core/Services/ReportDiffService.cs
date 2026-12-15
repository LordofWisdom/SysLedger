using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.Core.Services;

/// <summary>
/// Compares two persisted FullDeviceReport JSON snapshots to surface hardware, OS, security,
/// health score, finding, and installed software differences over time.
/// </summary>
public sealed class ReportDiffService
{
    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static FullDeviceReport? TryLoadJsonReport(string jsonFilePath)
    {
        if (string.IsNullOrWhiteSpace(jsonFilePath) || !File.Exists(jsonFilePath))
        {
            return null;
        }

        try
        {
            string raw = File.ReadAllText(jsonFilePath, Encoding.UTF8);
            using JsonDocument doc = JsonDocument.Parse(raw);
            if (doc.RootElement.TryGetProperty("report", out JsonElement reportEl))
            {
                return JsonSerializer.Deserialize<FullDeviceReport>(reportEl.GetRawText(), ReadOptions);
            }

            return JsonSerializer.Deserialize<FullDeviceReport>(raw, ReadOptions);
        }
        catch
        {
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
        string catHealth = loc.Get("nav.section.health");
        string catSw = loc.Get("nav.section.software");

        // 1. OS & Firmware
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

    private static void CompareText(ReportDiffResult result, string category, string field, string? baseline, string? current)
    {
        string a = (baseline ?? string.Empty).Trim();
        string b = (current ?? string.Empty).Trim();
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return;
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
