namespace ITDeviceReporting.Core.Models;

public enum DiffChangeKind
{
    Unchanged = 0,
    Changed = 1,
    Added = 2,
    Removed = 3,
    Improved = 4,
    Regressed = 5
}

public sealed class ReportDiffItem
{
    public string Category { get; set; } = string.Empty;
    public string Field { get; set; } = string.Empty;
    public string BaselineValue { get; set; } = string.Empty;
    public string CurrentValue { get; set; } = string.Empty;
    public string DeltaText { get; set; } = string.Empty;
    public DiffChangeKind Kind { get; set; } = DiffChangeKind.Changed;
}

public sealed class ReportDiffResult
{
    public string BaselineName { get; set; } = string.Empty;
    public string BaselineComputer { get; set; } = string.Empty;
    public DateTimeOffset BaselineDate { get; set; }
    public string CurrentName { get; set; } = string.Empty;
    public string CurrentComputer { get; set; } = string.Empty;
    public DateTimeOffset CurrentDate { get; set; }

    public int? HealthScoreDelta { get; set; }
    public double? RamGbDelta { get; set; }
    public double? SystemDriveFreeGbDelta { get; set; }
    public double? BatteryHealthDelta { get; set; }

    public List<ReportDiffItem> Items { get; set; } = [];

    public int ChangedCount => Items.Count(i => i.Kind == DiffChangeKind.Changed);
    public int ImprovedCount => Items.Count(i => i.Kind == DiffChangeKind.Improved);
    public int RegressedCount => Items.Count(i => i.Kind == DiffChangeKind.Regressed);
    public int AddedCount => Items.Count(i => i.Kind == DiffChangeKind.Added);
    public int RemovedCount => Items.Count(i => i.Kind == DiffChangeKind.Removed);
    public int TotalDifferences => Items.Count(i => i.Kind != DiffChangeKind.Unchanged);
}

public enum DiffOverallTrend
{
    Stable = 0,
    Improved = 1,
    Regressed = 2,
    Mixed = 3
}

public sealed class DiffAnalysisSummary
{
    public DiffOverallTrend Trend { get; init; } = DiffOverallTrend.Stable;
    public string TrendLabel { get; init; } = string.Empty;
    public string Headline { get; init; } = string.Empty;
    public List<string> Highlights { get; init; } = [];
}
