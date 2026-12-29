using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.App;

public partial class ReportDiffWindow : Window
{
    // SL-006: GridView has no star sizing; Field/Previous/Current share the free width in this ratio.
    private const double FieldShare = 210, BaselineShare = 225, CurrentShare = 225;
    private const double MinValueColumnWidth = 120;
    private readonly ILocalizer _loc;
    private readonly List<ReportArchiveEntry> _jsonEntries;
    private readonly ReportDiffService _diffService = new();
    private ReportDiffResult? _lastDiff;
    private DiffAnalysisSummary? _lastAnalysis;
    private List<DiffRowViewModel> _allRows = [];
    private bool _isInitializing = true;

    public ReportDiffWindow(
        ILocalizer loc,
        ReportArchiveEntry primaryEntry,
        IReadOnlyList<ReportArchiveEntry> allEntries,
        ReportArchiveEntry? preselectedTarget = null)
    {
        _loc = loc;
        _jsonEntries = allEntries
            .Where(e => !string.IsNullOrWhiteSpace(e.JsonPath) && File.Exists(e.JsonPath))
            .OrderByDescending(e => e.CreatedAt)
            .ToList();

        InitializeComponent();
        Rect workArea = SystemParameters.WorkArea;
        if (workArea.Height > 0 && Height > workArea.Height - 24) Height = Math.Max(MinHeight, workArea.Height - 24);
        if (workArea.Width > 0 && Width > workArea.Width - 24) Width = Math.Max(MinWidth, workArea.Width - 24);
        ThemeManager.AttachTitleBarTheme(this);

        Title = _loc.Get("diff.title");
        TxtDiffTitle.Text = _loc.Get("diff.title");
        TxtDiffSubtitle.Text = _loc.Get("center.compareHint");
        TxtBaselineLabel.Text = _loc.Get("diff.baseline");
        TxtCurrentLabel.Text = _loc.Get("diff.current");
        ColCategory.Header = _loc.Get("diff.col.category");
        ColField.Header = _loc.Get("diff.col.field");
        ColBaseline.Header = _loc.Get("diff.col.baseline");
        ColCurrent.Header = _loc.Get("diff.col.current");
        ColDelta.Header = _loc.Get("diff.col.delta");
        TxtNoDiff.Text = _loc.Get("diff.noDiff");
        ListDiffItems.SizeChanged += (_, _) => ResizeValueColumns();
        TxtDiffSearchPlaceholder.Text = _loc.Get("diff.filterSearchPlaceholder");
        BtnCopyAnalysis.Content = _loc.Get("diff.copyAnalysis");
        BtnClose.Content = _loc.Get("about.close");
        TxtDiffFooterHint.Text = _loc.Get("diff.chronologicalHint");

        foreach (ReportArchiveEntry entry in _jsonEntries)
        {
            // The automatic names end with the date already
            DateTimeOffset made = entry.CreatedAt.ToLocalTime();
            string label = entry.DisplayName.Contains(FormattableString.Invariant($"{made:yyyy-MM-dd_HH-mm}"), StringComparison.Ordinal) ? entry.DisplayName : $"{entry.DisplayName} ({made:yyyy-MM-dd HH:mm})";
            CmbPrimaryReport.Items.Add(new ComboBoxItem { Content = label, Tag = entry });
            CmbCompareTarget.Items.Add(new ComboBoxItem { Content = label, Tag = entry });
        }

        if (_jsonEntries.Count >= 2)
        {
            int idxA = _jsonEntries.FindIndex(e => e.Id.Equals(primaryEntry.Id, StringComparison.OrdinalIgnoreCase));
            if (idxA < 0) idxA = 0;

            int idxB = preselectedTarget is not null
                ? _jsonEntries.FindIndex(e => e.Id.Equals(preselectedTarget.Id, StringComparison.OrdinalIgnoreCase))
                : _jsonEntries.FindIndex(e => !e.Id.Equals(_jsonEntries[idxA].Id, StringComparison.OrdinalIgnoreCase) && e.Mode == _jsonEntries[idxA].Mode);

            if (idxB < 0 || idxB == idxA)
            {
                idxB = idxA == 0 ? 1 : 0;
            }

            // Place chronologically older entry in Left (Baseline) and newer in Right (Current)
            if (_jsonEntries[idxA].CreatedAt > _jsonEntries[idxB].CreatedAt)
            {
                (idxA, idxB) = (idxB, idxA);
            }

            CmbPrimaryReport.SelectedIndex = idxA;
            CmbCompareTarget.SelectedIndex = idxB;
            _isInitializing = false;
            RunComparison();
        }
        else
        {
            _isInitializing = false;
            ShowUnavailableState(_loc.Get("center.compareNoJson"));
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        RunComparison();
    }

    private void RunComparison()
    {
        if (CmbPrimaryReport.SelectedItem is not ComboBoxItem { Tag: ReportArchiveEntry entryA } ||
            CmbCompareTarget.SelectedItem is not ComboBoxItem { Tag: ReportArchiveEntry entryB })
        {
            return;
        }

        if (entryA.Id.Equals(entryB.Id, StringComparison.OrdinalIgnoreCase))
        {
            ShowUnavailableState(_loc.Get("diff.selectTwoDistinct"));
            return;
        }

        try
        {
            ReportDiffResult diff = _diffService.CompareFiles(entryA.JsonPath, entryB.JsonPath, _loc);
            DiffAnalysisSummary analysis = ReportDiffService.BuildAnalysis(diff, _loc);
            _lastDiff = diff;
            _lastAnalysis = analysis;
            RenderDiff(diff, analysis);
        }
        catch (Exception ex)
        {
            App.Logger.Warning("ReportDiff", $"Diff comparison failed: {ex.GetType().Name}");
            ShowUnavailableState(_loc.Get("center.compareNoJson"));
        }
    }

    private void ShowUnavailableState(string message)
    {
        _lastDiff = null;
        _lastAnalysis = null;
        _allRows = [];
        TxtBaselineValue.Text = "—";
        TxtCurrentValue.Text = "—";
        TxtAnalysisHeadline.Text = message;
        TxtSummaryStrip.Text = string.Empty;
        TxtTrendLabel.Text = "—";
        ListAnalysisHighlights.ItemsSource = null;
        ListDiffItems.ItemsSource = null;
        TxtNoDiff.Text = message;
        TxtNoDiff.Visibility = Visibility.Visible;
        BtnCopyAnalysis.IsEnabled = false;
        UpdateFilterLabels(0, 0, 0, 0, 0);
    }

    private void RenderDiff(ReportDiffResult diff, DiffAnalysisSummary analysis)
    {
        TxtBaselineValue.Text = $"{diff.BaselineComputer}  ·  {diff.BaselineDate.ToLocalTime():yyyy-MM-dd HH:mm}";
        TxtCurrentValue.Text = $"{diff.CurrentComputer}  ·  {diff.CurrentDate.ToLocalTime():yyyy-MM-dd HH:mm}";
        TxtAnalysisHeadline.Text = analysis.Headline;
        TxtTrendLabel.Text = analysis.TrendLabel;
        ListAnalysisHighlights.ItemsSource = analysis.Highlights;

        (string trendBg, string trendFg) = analysis.Trend switch
        {
            DiffOverallTrend.Improved => ("BadgeGreenBgBrush", "BadgeGreenFgBrush"),
            DiffOverallTrend.Regressed => ("BadgeRedBgBrush", "BadgeRedFgBrush"),
            DiffOverallTrend.Mixed => ("BadgeAmberBgBrush", "BadgeAmberFgBrush"),
            _ => ("BadgeBlueBgBrush", "BadgeBlueFgBrush")
        };
        if (TryFindResource(trendBg) is Brush tb) BadgeTrend.Background = tb;
        if (TryFindResource(trendFg) is Brush tf) TxtTrendLabel.Foreground = tf;

        TxtSummaryStrip.Text = _loc.Format(
            "diff.summary",
            diff.TotalDifferences,
            diff.ImprovedCount,
            diff.RegressedCount,
            diff.ChangedCount,
            diff.AddedCount + diff.RemovedCount);

        UpdateFilterLabels(
            diff.TotalDifferences,
            diff.RegressedCount,
            diff.ImprovedCount,
            diff.ChangedCount,
            diff.AddedCount + diff.RemovedCount);

        _allRows = diff.Items.Select(item =>
        {
            (string bgKey, string fgKey) = item.Kind switch
            {
                DiffChangeKind.Improved => ("BadgeGreenBgBrush", "BadgeGreenFgBrush"),
                DiffChangeKind.Regressed => ("BadgeRedBgBrush", "BadgeRedFgBrush"),
                DiffChangeKind.Added => ("BadgeBlueBgBrush", "BadgeBlueFgBrush"),
                DiffChangeKind.Removed => ("BadgeAmberBgBrush", "BadgeAmberFgBrush"),
                _ => ("BadgePurpleBgBrush", "BadgePurpleFgBrush")
            };

            return new DiffRowViewModel
            {
                Kind = item.Kind,
                Category = item.Category,
                Field = item.Field,
                BaselineValue = item.BaselineValue,
                CurrentValue = item.CurrentValue,
                DeltaText = item.DeltaText,
                BadgeBg = (TryFindResource(bgKey) as Brush) ?? Brushes.LightGray,
                BadgeFg = (TryFindResource(fgKey) as Brush) ?? Brushes.Black
            };
        }).ToList();

        BtnCopyAnalysis.IsEnabled = true;
        ApplyRowFilters();
    }

    private void UpdateFilterLabels(int all, int regressed, int improved, int changed, int addedRemoved)
    {
        RadFilterAll.Content = $"{_loc.Get("finding.filterAll")} ({all})";
        RadFilterRegressed.Content = $"{_loc.Get("diff.filter.regressed")} ({regressed})";
        RadFilterImproved.Content = $"{_loc.Get("diff.filter.improved")} ({improved})";
        RadFilterChanged.Content = $"{_loc.Get("diff.filter.changed")} ({changed})";
        RadFilterAddedRemoved.Content = $"{_loc.Get("diff.filter.addedRemoved")} ({addedRemoved})";
    }

    private void OnFilterChecked(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        ApplyRowFilters();
    }

    private void OnFilterChanged(object sender, TextChangedEventArgs e)
    {
        TxtDiffSearchPlaceholder.Visibility = string.IsNullOrEmpty(TxtDiffSearch.Text) ? Visibility.Visible : Visibility.Collapsed;
        if (_isInitializing) return;
        ApplyRowFilters();
    }

    private void ApplyRowFilters()
    {
        IEnumerable<DiffRowViewModel> filtered = _allRows;
        if (RadFilterRegressed.IsChecked == true)
            filtered = filtered.Where(r => r.Kind == DiffChangeKind.Regressed);
        else if (RadFilterImproved.IsChecked == true)
            filtered = filtered.Where(r => r.Kind == DiffChangeKind.Improved);
        else if (RadFilterChanged.IsChecked == true)
            filtered = filtered.Where(r => r.Kind == DiffChangeKind.Changed);
        else if (RadFilterAddedRemoved.IsChecked == true)
            filtered = filtered.Where(r => r.Kind is DiffChangeKind.Added or DiffChangeKind.Removed);

        string q = (TxtDiffSearch.Text ?? string.Empty).Trim();
        if (!string.IsNullOrWhiteSpace(q))
        {
            filtered = filtered.Where(r =>
                r.Category.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                r.Field.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                r.BaselineValue.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                r.CurrentValue.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        List<DiffRowViewModel> list = filtered.ToList();
        ListDiffItems.ItemsSource = list;
        TxtNoDiff.Text = _allRows.Count == 0 ? _loc.Get("diff.noDiff") : _loc.Get("diff.noFilterMatch");
        TxtNoDiff.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnCopyAnalysis(object sender, RoutedEventArgs e)
    {
        if (_lastDiff is null || _lastAnalysis is null) return;
        try
        {
            string md = ReportDiffService.BuildMarkdownSummary(_lastDiff, _lastAnalysis, _loc);
            Clipboard.SetText(md);
            BtnCopyAnalysis.Content = _loc.Get("result.copied");
            await Task.Delay(1600);
            BtnCopyAnalysis.Content = _loc.Get("diff.copyAnalysis");
        }
        catch
        {
            // Ignore clipboard contention
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    /// <summary>
    /// Category and Delta keep their fixed widths; Field, Previous and Current grow and shrink with the window
    /// so long values are not cut off at a fixed width.
    /// </summary>
    private void ResizeValueColumns()
    {
        double chrome = SystemParameters.VerticalScrollBarWidth + 12;
        double free = ListDiffItems.ActualWidth - ColCategory.ActualWidth - ColDelta.ActualWidth - chrome;
        if (free <= 0) return;

        double total = FieldShare + BaselineShare + CurrentShare;
        ColField.Width = Math.Max(MinValueColumnWidth, free * FieldShare / total);
        ColBaseline.Width = Math.Max(MinValueColumnWidth, free * BaselineShare / total);
        ColCurrent.Width = Math.Max(MinValueColumnWidth, free * CurrentShare / total);
    }

    private sealed class DiffRowViewModel
    {
        public required DiffChangeKind Kind { get; init; }
        public required string Category { get; init; }
        public required string Field { get; init; }
        public required string BaselineValue { get; init; }
        public required string CurrentValue { get; init; }
        public required string DeltaText { get; init; }
        public required Brush BadgeBg { get; init; }
        public required Brush BadgeFg { get; init; }
    }
}
