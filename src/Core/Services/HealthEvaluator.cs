using System.Globalization;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.Core.Services;

/// <summary>
/// Evaluates collected core inventory and telemetry into severity-ranked findings and an explainable 0–100 health score.
/// Unmeasured categories are excluded from weight normalization so unsupported sensors never penalize the score.
/// </summary>
public sealed class HealthEvaluator
{
    public HealthAnalysisResult Evaluate(
        CoreInventoryData core,
        HealthTelemetryData telemetry,
        bool isAdministrator,
        ILocalizer loc)
    {
        var result = new HealthAnalysisResult();
        var findings = result.Findings;
        var factors = result.ImpactFactors;

        // 1. CPU (Weight 10)
        int? cpuScore = EvaluateCpu(core, telemetry, loc, findings, factors);
        result.Categories.Add(new CategoryScore
        {
            Key = "cpu",
            DisplayName = loc.Get("health.cat.cpu"),
            Weight = 10,
            Score = cpuScore,
            Summary = cpuScore.HasValue ? $"{cpuScore}/100" : loc.Get("common.notMeasured")
        });

        // 2. RAM (Weight 12)
        int? ramScore = EvaluateRam(core, loc, findings, factors);
        result.Categories.Add(new CategoryScore
        {
            Key = "ram",
            DisplayName = loc.Get("health.cat.ram"),
            Weight = 12,
            Score = ramScore,
            Summary = ramScore.HasValue ? $"{ramScore}/100" : loc.Get("common.notMeasured")
        });

        // 3. Storage (Weight 22)
        int? storageScore = EvaluateStorage(core, telemetry, loc, findings, factors);
        result.Categories.Add(new CategoryScore
        {
            Key = "storage",
            DisplayName = loc.Get("health.cat.storage"),
            Weight = 22,
            Score = storageScore,
            Summary = storageScore.HasValue ? $"{storageScore}/100" : loc.Get("common.notMeasured")
        });

        // 4. Battery (Weight 8 — null on desktops without battery)
        int? batteryScore = EvaluateBattery(core, loc, findings, factors);
        result.Categories.Add(new CategoryScore
        {
            Key = "battery",
            DisplayName = loc.Get("health.cat.battery"),
            Weight = 8,
            Score = batteryScore,
            Summary = batteryScore.HasValue ? $"{batteryScore}/100" : loc.Get("common.notMeasured")
        });

        // 5. Operating System (Weight 18)
        int? osScore = EvaluateOs(core, telemetry, loc, findings, factors);
        result.Categories.Add(new CategoryScore
        {
            Key = "os",
            DisplayName = loc.Get("health.cat.os"),
            Weight = 18,
            Score = osScore,
            Summary = osScore.HasValue ? $"{osScore}/100" : loc.Get("common.notMeasured")
        });

        // 6. Security (Weight 22)
        int? secScore = EvaluateSecurity(core, telemetry, isAdministrator, loc, findings, factors);
        result.Categories.Add(new CategoryScore
        {
            Key = "security",
            DisplayName = loc.Get("health.cat.security"),
            Weight = 22,
            Score = secScore,
            Summary = secScore.HasValue ? $"{secScore}/100" : loc.Get("common.notMeasured")
        });

        // 7. Network (Weight 8)
        int? netScore = EvaluateNetwork(core, telemetry, loc, findings, factors);
        result.Categories.Add(new CategoryScore
        {
            Key = "network",
            DisplayName = loc.Get("health.cat.network"),
            Weight = 8,
            Score = netScore,
            Summary = netScore.HasValue ? $"{netScore}/100" : loc.Get("common.notMeasured")
        });

        // Informational notice when running without admin privileges
        if (!isAdministrator)
        {
            findings.Add(BuildFinding(
                "PRIV-01",
                "issue.priv.standard",
                loc.Get("component.privilege"),
                loc.Get("home.privilegeStandard"),
                loc.Get("home.privilegeAdmin"),
                FindingSeverity.Informational,
                StandardsCatalog.MsBaseline,
                loc));
        }

        // Sort findings by severity descending
        findings.Sort((a, b) => b.Severity.CompareTo(a.Severity));

        // Normalized weighted average across measured categories only
        double weightedSum = 0;
        int totalWeight = 0;
        foreach (CategoryScore cat in result.Categories)
        {
            if (cat.Score.HasValue)
            {
                weightedSum += cat.Score.Value * cat.Weight;
                totalWeight += cat.Weight;
            }
        }

        result.HasMeasuredScore = totalWeight > 0;
        int overall = totalWeight > 0 ? (int)Math.Round(weightedSum / totalWeight) : 0;

        // Critical finding caps
        int critCount = result.CriticalCount;
        if (totalWeight > 0)
        {
            if (critCount >= 2 && overall > 39)
            {
                overall = 39;
                factors.Add(loc.Format("factor.critCapTwo", critCount));
            }
            else if (critCount == 1 && overall > 59)
            {
                overall = 59;
                factors.Add(loc.Get("factor.critCapOne"));
            }
        }

        result.OverallScore = Math.Clamp(overall, 0, 100);
        PopulateDataCoverage(core, telemetry, isAdministrator, loc, result);
        (result.StatusCategoryKey, result.StatusCategoryLabel) = ResolveStatusCategory(result, totalWeight, loc);
        if (!result.HasMeasuredScore || result.StatusCategoryKey.Equals("insufficient", StringComparison.OrdinalIgnoreCase))
        {
            result.ScoreBandKey = "insufficient";
            result.ScoreBandLabel = result.StatusCategoryLabel;
        }
        else
        {
            (result.ScoreBandKey, result.ScoreBandLabel) = ResolveScoreBand(result.OverallScore, loc);
        }
        return result;
    }

    public static (string Key, string Label) ResolveStatusCategory(HealthAnalysisResult result, int measuredCategoryWeight, ILocalizer loc)
    {
        if (measuredCategoryWeight <= 0 || result.DataCoveragePercent < 35)
        {
            return ("insufficient", loc.Get("health.status.insufficient"));
        }

        if (result.CriticalCount > 0 || result.OverallScore < 55)
        {
            return ("critical", loc.Get("health.status.critical"));
        }

        if (result.HighCount > 0 || result.OverallScore < 80)
        {
            return ("attention", loc.Get("health.status.attention"));
        }

        return ("good", loc.Get("health.status.good"));
    }

    /// <summary>
    /// Computes an explicit telemetry coverage percentage (0–100) separated from hardware health,
    /// so permission-restricted probes are transparently visible without misrepresenting device health.
    /// </summary>
    private static void PopulateDataCoverage(
        CoreInventoryData core,
        HealthTelemetryData telemetry,
        bool isAdministrator,
        ILocalizer loc,
        HealthAnalysisResult result)
    {
        int total = 0;
        int measured = 0;

        void Probe(bool available)
        {
            total++;
            if (available) measured++;
        }

        // Core hardware & OS probes
        Probe(core.CpuCurrentLoadPercent.HasValue);
        Probe(core.TotalRamGb > 0 && core.FreeRamGb.HasValue);
        Probe(core.LogicalDisks.Count > 0);
        Probe(telemetry.DiskHealth.Count > 0 && telemetry.DiskHealth.Any(d => d.SmartReliability is DataReliability.Verified or DataReliability.Supported));
        Probe(telemetry.CriticalServices.Count > 0);
        Probe(telemetry.KernelPowerOrBugCheckCount.HasValue || telemetry.DiskErrorEventCount.HasValue);

        // Security probes
        Probe(core.Security.SecureBootEnabled.HasValue);
        Probe(core.Security.TpmReady.HasValue || core.Security.TpmPresent.HasValue);
        Probe(core.Security.BitLockerProtected.HasValue);
        Probe(core.Security.AntivirusActive.HasValue);
        Probe(telemetry.FirewallDomainEnabled.HasValue || telemetry.FirewallPrivateEnabled.HasValue || telemetry.FirewallPublicEnabled.HasValue);
        Probe(telemetry.UacEnabled.HasValue);

        // Network & optional battery probes
        Probe(telemetry.GatewayPingSuccess.HasValue || telemetry.DnsTcp53Success.HasValue || core.NetworkAdapters.Count > 0);
        if (core.Battery is not null)
        {
            Probe(core.Battery.HealthPercent.HasValue);
        }

        int pct = total > 0 ? (int)Math.Round(measured * 100.0 / total) : 100;
        result.TotalProbesCount = total;
        result.MeasuredProbesCount = measured;
        result.DataCoveragePercent = Math.Clamp(pct, 0, 100);
        string priv = isAdministrator ? loc.Get("common.adminShort") : loc.Get("common.standardUserShort");
        result.DataCoverageSummary = $"{result.DataCoveragePercent}% ({measured}/{total} · {priv})";
    }

    private static int? EvaluateCpu(
        CoreInventoryData core,
        HealthTelemetryData tel,
        ILocalizer loc,
        List<HealthFinding> findings,
        List<string> factors)
    {
        if (!core.CpuCurrentLoadPercent.HasValue && !tel.CpuTemperatureC.HasValue)
        {
            return null;
        }

        int score = 100;

        if (core.CpuCurrentLoadPercent is >= 90)
        {
            score -= 15;
            factors.Add(loc.Format("factor.cpuLoad", core.CpuCurrentLoadPercent.Value));
            findings.Add(BuildFinding("CPU-01", "issue.cpu.highLoad", loc.Get("component.cpu"),
                $"{core.CpuCurrentLoadPercent}%", "< 85%", FindingSeverity.Medium, StandardsCatalog.Iso19770, loc));
        }

        if (tel.CpuTemperatureC is >= 90)
        {
            score -= 35;
            factors.Add(loc.Format("factor.cpuTemp", tel.CpuTemperatureC.Value, 35));
            findings.Add(BuildFinding("CPU-02", "issue.cpu.highTemp", loc.Get("component.cpu"),
                $"{tel.CpuTemperatureC} °C", "< 85 °C", FindingSeverity.High, StandardsCatalog.Iso19770, loc));
        }
        else if (tel.CpuTemperatureC is >= 85)
        {
            score -= 15;
            factors.Add(loc.Format("factor.cpuTemp", tel.CpuTemperatureC.Value, 15));
            findings.Add(BuildFinding("CPU-02", "issue.cpu.highTemp", loc.Get("component.cpu"),
                $"{tel.CpuTemperatureC} °C", "< 85 °C", FindingSeverity.Medium, StandardsCatalog.Iso19770, loc));
        }

        return Math.Clamp(score, 0, 100);
    }

    private static int? EvaluateRam(
        CoreInventoryData core,
        ILocalizer loc,
        List<HealthFinding> findings,
        List<string> factors)
    {
        if (core.TotalRamGb <= 0 || !core.FreeRamGb.HasValue)
        {
            return null;
        }

        double usedPercent = Math.Round((core.TotalRamGb - core.FreeRamGb.Value) * 100.0 / core.TotalRamGb, 1);
        int score = 100;
        string freeWord = loc.LanguageCode == "tr-TR" ? "boş" : "free";

        if (usedPercent >= 92)
        {
            score -= 40;
            factors.Add(loc.Format("factor.ramUsage", $"{usedPercent:0.#}", 40));
            findings.Add(BuildFinding("RAM-01", "issue.ram.critical", loc.Get("component.ram"),
                $"{usedPercent:0.#}% ({core.FreeRamGb:0.#} GB {freeWord})", "< 85%", FindingSeverity.High, StandardsCatalog.Iso19770, loc));
        }
        else if (usedPercent >= 85)
        {
            score -= 15;
            factors.Add(loc.Format("factor.ramUsage", $"{usedPercent:0.#}", 15));
            findings.Add(BuildFinding("RAM-02", "issue.ram.high", loc.Get("component.ram"),
                $"{usedPercent:0.#}% ({core.FreeRamGb:0.#} GB {freeWord})", "< 85%", FindingSeverity.Medium, StandardsCatalog.Iso19770, loc));
        }

        return Math.Clamp(score, 0, 100);
    }

    /// <summary>"Critical · SMART Failure Predicted"; the second part only when the prediction is what was read.</summary>
    private static string DescribeUnhealthyDisk(DiskHealthTelemetry disk, ILocalizer loc)
    {
        string prediction = disk.SmartFailurePredicted == true ? loc.Get("common.smartFailed") : string.Empty;
        string health = disk.HealthStatus switch
        {
            DiskHealthRules.Unhealthy => loc.Get("common.critical"),
            DiskHealthRules.Warning => loc.Get("common.warning"),
            _ => string.Empty
        };
        return string.Join(" · ", new[] { health, prediction }.Where(t => t.Length > 0));
    }

    private static int? EvaluateStorage(
        CoreInventoryData core,
        HealthTelemetryData tel,
        ILocalizer loc,
        List<HealthFinding> findings,
        List<string> factors)
    {
        LogicalDiskInfo? cDrive = core.LogicalDisks.FirstOrDefault(d => d.DriveLetter.Equals("C:", StringComparison.OrdinalIgnoreCase));
        if (cDrive is null && tel.DiskHealth.Count == 0 && !tel.DiskErrorEventCount.HasValue)
        {
            return null;
        }

        int score = 100;
        string storageComp = loc.Get("component.storage");

        foreach (DiskHealthTelemetry disk in tel.DiskHealth)
        {
            bool unhealthy = disk.SmartFailurePredicted == true ||
                             disk.HealthStatus.Equals("Unhealthy", StringComparison.OrdinalIgnoreCase);
            if (unhealthy)
            {
                score -= 60;
                factors.Add(loc.Format("factor.diskSmart", disk.Model));
                findings.Add(BuildFinding("DSK-01", "issue.disk.smart", $"{storageComp} ({disk.Model})",
                    DescribeUnhealthyDisk(disk, loc),
                    loc.Get("common.healthy"), FindingSeverity.Critical, StandardsCatalog.Iso27001, loc));
            }

            if (disk.WearPercent is >= 85)
            {
                score -= 25;
                factors.Add(loc.Format("factor.diskWear", disk.Model, disk.WearPercent.Value));
                findings.Add(BuildFinding("DSK-04", "issue.disk.wearHigh", $"{storageComp} ({disk.Model})",
                    $"{disk.WearPercent}%", "< 80%", FindingSeverity.High, StandardsCatalog.Iso19770, loc));
            }
            else if (!unhealthy && disk.HealthStatus.Equals(DiskHealthRules.Warning, StringComparison.OrdinalIgnoreCase))
            {
                // Windows also warns because of wear; that drive already has its finding above and is not counted twice.
                score -= 25;
                factors.Add(loc.Format("factor.diskWarning", disk.Model));
                findings.Add(BuildFinding("DSK-06", "issue.disk.warning", $"{storageComp} ({disk.Model})",
                    loc.Get("common.warning"), loc.Get("common.healthy"), FindingSeverity.Medium, StandardsCatalog.Iso27001, loc));
            }
        }

        if (cDrive is not null)
        {
            if (cDrive.FreePercent < 10 || cDrive.FreeGb < 15)
            {
                score -= 35;
                factors.Add(loc.Format("factor.diskSpace", $"{cDrive.FreeGb:0.#}", $"{cDrive.FreePercent:0.#}", 35));
                findings.Add(BuildFinding("DSK-02", "issue.disk.spaceCritical", $"{storageComp} (C:)",
                    $"{cDrive.FreeGb:0.#} GB ({cDrive.FreePercent:0.#}%)", ">= 20% / >= 15 GB", FindingSeverity.High, StandardsCatalog.MsBaseline, loc));
            }
            else if (cDrive.FreePercent < 20)
            {
                score -= 15;
                factors.Add(loc.Format("factor.diskSpace", $"{cDrive.FreeGb:0.#}", $"{cDrive.FreePercent:0.#}", 15));
                findings.Add(BuildFinding("DSK-03", "issue.disk.spaceLow", $"{storageComp} (C:)",
                    $"{cDrive.FreeGb:0.#} GB ({cDrive.FreePercent:0.#}%)", ">= 20%", FindingSeverity.Medium, StandardsCatalog.MsBaseline, loc));
            }
        }

        if (tel.DiskErrorEventCount is >= 5)
        {
            score -= 25;
            factors.Add(loc.Format("factor.diskEvents", tel.DiskErrorEventCount.Value));
            findings.Add(BuildFinding("DSK-05", "issue.disk.events", loc.Get("component.storageEventLog"),
                $"{tel.DiskErrorEventCount}", "0", FindingSeverity.High, StandardsCatalog.NistCsf, loc));
        }

        return Math.Clamp(score, 0, 100);
    }

    private static int? EvaluateBattery(
        CoreInventoryData core,
        ILocalizer loc,
        List<HealthFinding> findings,
        List<string> factors)
    {
        if (core.Battery?.HealthPercent is null)
        {
            return null;
        }

        double health = core.Battery.HealthPercent.Value;
        int score = 100;

        if (health < 50)
        {
            score = 35;
            factors.Add(loc.Format("factor.batteryHealth", $"{health:0.#}", 65));
            findings.Add(BuildFinding("BAT-01", "issue.battery.critical", loc.Get("component.battery"),
                $"{health:0.#}%", ">= 70%", FindingSeverity.High, StandardsCatalog.Iso19770, loc));
        }
        else if (health < 70)
        {
            score = 70;
            factors.Add(loc.Format("factor.batteryHealth", $"{health:0.#}", 30));
            findings.Add(BuildFinding("BAT-02", "issue.battery.worn", loc.Get("component.battery"),
                $"{health:0.#}%", ">= 70%", FindingSeverity.Medium, StandardsCatalog.Iso19770, loc));
        }

        return score;
    }

    private static int? EvaluateOs(
        CoreInventoryData core,
        HealthTelemetryData tel,
        ILocalizer loc,
        List<HealthFinding> findings,
        List<string> factors)
    {
        bool measuredAny =
            tel.PendingReboot ||
            core.Uptime.HasValue ||
            tel.KernelPowerOrBugCheckCount.HasValue ||
            tel.WheaErrorEventCount.HasValue ||
            tel.ServiceCrashEventCount.HasValue ||
            tel.CriticalServices.Count > 0 ||
            core.Security.LicenseStatusCode.HasValue ||
            tel.CrashDumps.Last30DaysDumpCount > 0 ||
            tel.LastHotFixDate.HasValue ||
            tel.WindowsUpdateStatus.LastSuccessfulUpdateDate.HasValue;

        if (!measuredAny)
        {
            return null;
        }

        int score = 100;

        if (tel.PendingReboot)
        {
            score -= 10;
            factors.Add(loc.Get("factor.pendingReboot"));
            findings.Add(BuildFinding("OS-01", "issue.os.reboot", loc.Get("component.os"),
                string.Join(", ", tel.PendingRebootReasons), loc.Get("common.no"), FindingSeverity.Low, StandardsCatalog.CisControls, loc));
        }

        if (core.Uptime.HasValue && core.Uptime.Value.TotalDays > 14)
        {
            score -= 10;
            factors.Add(loc.Format("factor.uptime", (int)core.Uptime.Value.TotalDays));
            findings.Add(BuildFinding("OS-02", "issue.os.uptime", loc.Get("component.os"),
                core.UptimeText, loc.LanguageCode == "tr-TR" ? "<= 14 gün" : "<= 14 days", FindingSeverity.Low, StandardsCatalog.MsBaseline, loc));
        }

        if (tel.KernelPowerOrBugCheckCount is > 0)
        {
            int penalty = tel.KernelPowerOrBugCheckCount >= 3 ? 35 : 20;
            score -= penalty;
            factors.Add(loc.Format("factor.osCrash", tel.KernelPowerOrBugCheckCount.Value, penalty));
            int crashTotal = tel.KernelPowerOrBugCheckCount.Value;
            int bsod = Math.Min(crashTotal, tel.BsodEventCount ?? 0);
            findings.Add(BuildFinding("OS-03", "issue.os.crash", loc.Get("component.osEventLog"),
                loc.Format("issue.os.crash.breakdown", crashTotal, bsod, crashTotal - bsod), "0",
                tel.KernelPowerOrBugCheckCount >= 3 ? FindingSeverity.High : FindingSeverity.Medium,
                StandardsCatalog.NistCsf, loc));
        }

        if (tel.WheaErrorEventCount is > 0)
        {
            score -= 30;
            factors.Add(loc.Format("factor.whea", tel.WheaErrorEventCount.Value));
            findings.Add(BuildFinding("OS-04", "issue.os.whea", loc.Get("component.whea"),
                $"{tel.WheaErrorEventCount}", "0", FindingSeverity.High, StandardsCatalog.Iso19770, loc));
        }

        // Only flag critical services that are genuinely broken:
        // - Explicitly Disabled (even if trigger-started like wuauserv), OR
        // - Always-running Automatic service that is Stopped (excluding WinDefend when a third-party AV is active).
        bool thirdPartyAvActive = core.Security.AntivirusActive == true &&
                                  !string.IsNullOrWhiteSpace(core.Security.AntivirusText) &&
                                  !core.Security.AntivirusText.Contains("Windows Defender (Aktif)", StringComparison.OrdinalIgnoreCase) &&
                                  !core.Security.AntivirusText.Contains("Windows Defender (Active)", StringComparison.OrdinalIgnoreCase);

        List<ServiceStateInfo> brokenCritical = tel.CriticalServices.Where(s =>
        {
            if (!s.IsCritical) return false;
            if (s.ServiceName.Equals("WinDefend", StringComparison.OrdinalIgnoreCase) && thirdPartyAvActive) return false;
            if (s.StartMode.Equals("Disabled", StringComparison.OrdinalIgnoreCase)) return true;
            if (s.IsTriggerOrManual || s.StartMode.Equals("Manual", StringComparison.OrdinalIgnoreCase)) return false;
            return !s.IsRunning;
        }).ToList();

        if (brokenCritical.Count > 0)
        {
            int penalty = Math.Min(30, brokenCritical.Count * 15);
            score -= penalty;
            string names = string.Join(", ", brokenCritical.Select(s => s.ServiceName));
            factors.Add(loc.Format("factor.stoppedServices", names, penalty));
            findings.Add(BuildFinding("OS-05", "issue.os.service", loc.Get("component.services"),
                names, loc.Get("common.active"), FindingSeverity.High, StandardsCatalog.MsBaseline, loc));
        }

        if (core.Security.LicenseStatusCode.HasValue && core.Security.LicenseStatusCode.Value != 1)
        {
            score -= 15;
            factors.Add(loc.Format("factor.license", core.Security.LicenseText));
            findings.Add(BuildFinding("OS-06", "issue.os.license", loc.Get("component.licensing"),
                core.Security.LicenseText, loc.LanguageCode == "tr-TR" ? "Etkinleştirildi" : "Licensed", FindingSeverity.Medium, StandardsCatalog.Iso19770, loc));
        }

        // 30-day BSOD Minidump files (only penalize additionally if Event Log did not already capture the crash)
        if (tel.CrashDumps.Last30DaysDumpCount > 0 && (tel.KernelPowerOrBugCheckCount ?? 0) == 0)
        {
            int dumpPenalty = tel.CrashDumps.Last30DaysDumpCount >= 2 ? 20 : 10;
            score -= dumpPenalty;
            factors.Add(loc.Format("factor.crashDumps", tel.CrashDumps.Last30DaysDumpCount, dumpPenalty));
            findings.Add(BuildFinding("OS-07", "issue.os.crashDumps", loc.Get("component.crashDumps"),
                $"{tel.CrashDumps.Last30DaysDumpCount}", "0",
                tel.CrashDumps.Last30DaysDumpCount >= 2 ? FindingSeverity.High : FindingSeverity.Medium,
                StandardsCatalog.NistCsf, loc));
        }

        // Repeated Windows Service Crashes (threshold >= 3 avoids penalizing a single isolated transient event)
        if (tel.ServiceCrashEventCount is >= 3)
        {
            score -= 12;
            factors.Add(loc.Format("factor.serviceCrash", tel.ServiceCrashEventCount.Value));
            string crashValue = tel.ServiceCrashTopServices.Count > 0
                ? $"{tel.ServiceCrashEventCount} — {string.Join(", ", tel.ServiceCrashTopServices)}"
                : $"{tel.ServiceCrashEventCount}";
            findings.Add(BuildFinding("OS-08", "issue.os.serviceCrash", loc.Get("component.services"),
                crashValue, "< 3", FindingSeverity.Medium, StandardsCatalog.MsBaseline, loc));
        }

        // Stale Windows Updates (> 90 days since last verified update)
        DateTimeOffset? lastUpd = tel.WindowsUpdateStatus.LastSuccessfulUpdateDate ?? tel.LastHotFixDate;
        if (lastUpd.HasValue && (DateTimeOffset.Now - lastUpd.Value).TotalDays > 90)
        {
            int daysOld = (int)(DateTimeOffset.Now - lastUpd.Value).TotalDays;
            score -= 12;
            factors.Add(loc.Format("factor.staleUpdate", daysOld));
            findings.Add(BuildFinding("OS-09", "issue.os.staleUpdate", loc.Get("component.windowsUpdate"),
                lastUpd.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), loc.LanguageCode == "tr-TR" ? "<= 90 gün" : "<= 90 days",
                FindingSeverity.Medium, StandardsCatalog.CisControls, loc));
        }

        return Math.Clamp(score, 0, 100);
    }

    private static int? EvaluateSecurity(
        CoreInventoryData core,
        HealthTelemetryData tel,
        bool isAdministrator,
        ILocalizer loc,
        List<HealthFinding> findings,
        List<string> factors)
    {
        int score = 100;
        bool measuredAny = false;

        if (core.Security.SecureBootEnabled.HasValue)
        {
            measuredAny = true;
            if (!core.Security.SecureBootEnabled.Value)
            {
                score -= 15;
                factors.Add(loc.Get("factor.secureBoot"));
                bool legacyBoot = core.Security.FirmwareType == "Legacy BIOS";
                findings.Add(BuildFinding("SEC-01", legacyBoot ? "issue.sec.legacyBoot" : "issue.sec.secureBoot", loc.Get("component.secureBoot"),
                    legacyBoot ? loc.Get("secureBoot.legacyBios") : loc.Get("common.disabled"),
                    legacyBoot ? "UEFI + Secure Boot" : loc.Get("common.enabled"),
                    FindingSeverity.Medium, StandardsCatalog.MsBaseline, loc));
            }
        }

        if (core.Security.TpmReady.HasValue)
        {
            measuredAny = true;
            if (!core.Security.TpmReady.Value)
            {
                score -= 15;
                factors.Add(loc.Get("factor.tpmNotReady"));
                findings.Add(BuildFinding("SEC-02", "issue.sec.tpm", loc.Get("component.tpm"),
                    core.Security.TpmText, "TPM 2.0", FindingSeverity.Medium, StandardsCatalog.CisControls, loc));
            }
        }
        else if (isAdministrator && core.Security.TpmPresent == false)
        {
            measuredAny = true;
            score -= 15;
            factors.Add(loc.Get("factor.tpmMissing"));
            findings.Add(BuildFinding("SEC-02", "issue.sec.tpm", loc.Get("component.tpm"),
                core.Security.TpmText, "TPM 2.0", FindingSeverity.Medium, StandardsCatalog.CisControls, loc));
        }

        if (core.Security.BitLockerProtected.HasValue)
        {
            measuredAny = true;
            if (!core.Security.BitLockerProtected.Value)
            {
                score -= 20;
                factors.Add(loc.Get("factor.bitlocker"));
                HealthFinding bitLocker = BuildFinding("SEC-03", "issue.sec.bitlocker", loc.Get("component.bitlocker"),
                    core.Security.BitLockerText, loc.Get("common.enabled"), FindingSeverity.High, StandardsCatalog.Iso27001, loc);
                // Without a usable TPM, BitLocker on the OS drive needs a startup PIN/password or USB key (policy change).
                if (core.Security.TpmPresent == false || core.Security.TpmReady == false)
                {
                    bitLocker.Recommendation = $"{bitLocker.Recommendation} {loc.Get("issue.sec.bitlocker.noTpm")}";
                }

                findings.Add(bitLocker);
            }
        }

        bool? avEffective = core.Security.AntivirusActive ?? tel.DefenderRealTimeEnabled;
        if (avEffective.HasValue)
        {
            measuredAny = true;
            if (!avEffective.Value)
            {
                score -= 35;
                factors.Add(loc.Get("factor.avInactive"));
                findings.Add(BuildFinding("SEC-04", "issue.sec.av", loc.Get("component.antivirus"),
                    loc.Get("common.inactive"), loc.Get("common.active"), FindingSeverity.Critical, StandardsCatalog.CisControls, loc));
            }
        }

        if (tel.FirewallDomainEnabled.HasValue || tel.FirewallPrivateEnabled.HasValue || tel.FirewallPublicEnabled.HasValue)
        {
            measuredAny = true;
            if (tel.FirewallDomainEnabled == false || tel.FirewallPrivateEnabled == false || tel.FirewallPublicEnabled == false)
            {
                score -= 20;
                factors.Add(loc.Get("factor.firewall"));
                findings.Add(BuildFinding("SEC-05", "issue.sec.firewall", loc.Get("component.firewall"),
                    tel.FirewallSummaryText, loc.Get("common.enabled"), FindingSeverity.High, StandardsCatalog.NistCsf, loc));
            }
        }

        if (tel.UacEnabled.HasValue)
        {
            measuredAny = true;
            if (!tel.UacEnabled.Value)
            {
                score -= 15;
                factors.Add(loc.Get("factor.uac"));
                findings.Add(BuildFinding("SEC-06", "issue.sec.uac", loc.Get("component.uac"),
                    loc.Get("common.disabled"), loc.Get("common.enabled"), FindingSeverity.High, StandardsCatalog.MsBaseline, loc));
            }
        }

        return measuredAny ? Math.Clamp(score, 0, 100) : null;
    }

    private static int? EvaluateNetwork(
        CoreInventoryData core,
        HealthTelemetryData tel,
        ILocalizer loc,
        List<HealthFinding> findings,
        List<string> factors)
    {
        if (core.NetworkAdapters.Count == 0)
        {
            findings.Add(BuildFinding("NET-01", "issue.net.noActive", loc.Get("component.network"),
                loc.Get("common.disconnected"), loc.Get("common.connected"), FindingSeverity.Informational, StandardsCatalog.NistCsf, loc));
            return null;
        }

        int score = 100;
        if (tel.GatewayPingSuccess == false)
        {
            score -= 20;
            factors.Add(loc.Format("factor.gatewayPing", tel.TestedGateway));
            findings.Add(BuildFinding("NET-02", "issue.net.gateway", loc.Get("component.networkGateway"),
                $"{tel.TestedGateway} ({loc.Get("common.unavailable")})", loc.Get("common.connected"), FindingSeverity.Low, StandardsCatalog.NistCsf, loc));
        }

        if (tel.DnsTcp53Success == false)
        {
            score -= 25;
            factors.Add(loc.Format("factor.dnsCheck", tel.TestedDnsServer));
            findings.Add(BuildFinding("NET-03", "issue.net.dns", loc.Get("component.networkDns"),
                $"{tel.TestedDnsServer}:53 ({loc.Get("common.unavailable")})", loc.Get("common.connected"), FindingSeverity.Medium, StandardsCatalog.NistCsf, loc));
        }

        return Math.Clamp(score, 0, 100);
    }

    private static HealthFinding BuildFinding(
        string id,
        string keyPrefix,
        string component,
        string currentValue,
        string expectedValue,
        FindingSeverity severity,
        string standard,
        ILocalizer loc)
    {
        return new HealthFinding
        {
            Id = id,
            Title = loc.Get($"{keyPrefix}.title"),
            Component = component,
            CurrentValue = currentValue,
            ExpectedValue = expectedValue,
            Severity = severity,
            CauseAndRisk = loc.Get($"{keyPrefix}.cause"),
            Recommendation = loc.Get($"{keyPrefix}.rec"),
            AdvancedInvestigation = loc.Get($"{keyPrefix}.adv"),
            StandardReference = standard
        };
    }

    public static (string Key, string Label) ResolveScoreBand(int score, ILocalizer loc) => score switch
    {
        >= 90 => ("excellent", loc.Get("health.band.excellent")),
        >= 75 => ("good", loc.Get("health.band.good")),
        >= 60 => ("monitor", loc.Get("health.band.monitor")),
        >= 40 => ("risky", loc.Get("health.band.risky")),
        _ => ("critical", loc.Get("health.band.critical"))
    };
}
