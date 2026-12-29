using System.Globalization;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.App.ViewModels;

/// <summary>What a report says about the device, short enough for a card. Nothing here is measured or guessed again.</summary>
public sealed class DeviceCard
{
    public DeviceCard(FullDeviceReport report, ILocalizer loc)
    {
        CoreInventoryData core = report.Core;
        HealthAnalysisResult? health = report.Health;
        CultureInfo culture = CultureInfo.GetCultureInfo(loc.LanguageCode);
        string unread = loc.Get("common.unverified");
        string Or(string? value) => string.IsNullOrWhiteSpace(value) ? unread : value.Trim();

        Name = Or(core.ComputerName.Length > 0 ? core.ComputerName : report.ComputerName);
        Model = Or(core.Model.StartsWith(core.Manufacturer, StringComparison.OrdinalIgnoreCase) ? core.Model : $"{core.Manufacturer} {core.Model}");
        Serial = Or(core.SerialNumber);
        IsLaptop = core.Battery is not null;
        ReadAt = report.GeneratedAt.ToLocalTime().ToString("g", culture);
        ReadAtLine = loc.Format("main.readAt", ReadAt);
        SerialLine = loc.Format("main.serial", Serial);

        Facts =
        [
            new("windows", loc.Get("main.fact.os"), Or(core.OsSummary.Length > 0 ? core.OsSummary : core.OsCaption)),
            new("cpu", loc.Get("main.fact.cpu"), Or(core.CpuName.Length > 0 ? core.CpuName : core.CpuSummary)),
            new("ram", loc.Get("main.fact.ram"), Or(core.RamTotalSummary)),
            new("disk", loc.Get("main.fact.disk"), Or(core.StorageSummary)),
            new("gpu", loc.Get("main.fact.gpu"), Or(core.GpuSummary)),
            new("battery", loc.Get("main.fact.battery"), Or(core.BatterySummary)),
        ];
        Security =
        [
            new("lock", "BitLocker", Or(core.Security.BitLockerText)),
            new("chip", "TPM", Or(core.Security.TpmText)),
            new("shield", "Secure Boot", Or(core.Security.SecureBootText)),
            new("bug", loc.Get("main.fact.antivirus"), Or(core.Security.AntivirusText)),
        ];

        HasScore = health is { HasMeasuredScore: true };
        Score = HasScore ? health!.OverallScore : null;
        ScoreText = Score?.ToString(CultureInfo.InvariantCulture) ?? "–";
        Band = HasScore ? health!.ScoreBandLabel : loc.Get("main.noScore");
        Coverage = health?.DataCoveragePercent;
        CoverageText = health?.DataCoverageSummary ?? string.Empty;
        Parts = health?.Categories.Select(c => new ScorePart(c.DisplayName, c.Score, c.Score?.ToString(CultureInfo.InvariantCulture) ?? loc.Get("common.notMeasured"))).ToList() ?? [];
        Findings = health?.Findings
            .Where(f => f.Severity != FindingSeverity.Informational)
            .OrderByDescending(f => Rank(f.Severity))
            .Select(f => new FindingItem(f.Title, f.Recommendation, loc.Get($"main.level.{Level(f.Severity)}"), Level(f.Severity)))
            .ToList() ?? [];
        FindingsLine = !HasScore ? string.Empty : Findings.Count == 0 ? loc.Get("main.findings.none") : loc.Format("main.findings.count", Findings.Count);
        SoftwareLine = core.InstalledSoftware.Count == 0 ? string.Empty : loc.Format("main.software", core.InstalledSoftware.Count);
    }

    public string Name { get; }
    public string Model { get; }
    public string Serial { get; }
    public string SerialLine { get; }
    public bool IsLaptop { get; }
    public string Icon => IsLaptop ? "laptop" : "desktop";
    public string ReadAt { get; }
    public string ReadAtLine { get; }
    public IReadOnlyList<Fact> Facts { get; }
    public IReadOnlyList<Fact> Security { get; }
    public bool HasScore { get; }
    public int? Score { get; }
    public string ScoreText { get; }
    public string Band { get; }
    public int? Coverage { get; }
    public string CoverageText { get; }
    public IReadOnlyList<ScorePart> Parts { get; }
    public IReadOnlyList<FindingItem> Findings { get; }
    public IReadOnlyList<FindingItem> TopFindings => Findings.Take(4).ToList();
    public string FindingsLine { get; }
    public string SoftwareLine { get; }

    private static string Level(FindingSeverity severity) => severity switch
    {
        FindingSeverity.Critical or FindingSeverity.High => "high",
        FindingSeverity.Medium => "medium",
        _ => "low",
    };

    private static int Rank(FindingSeverity severity) => severity switch
    {
        FindingSeverity.Critical => 4,
        FindingSeverity.High => 3,
        FindingSeverity.Medium => 2,
        FindingSeverity.Low => 1,
        _ => 0,
    };
}
