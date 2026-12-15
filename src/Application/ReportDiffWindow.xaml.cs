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
    private readonly ILocalizer _loc;
    private readonly ReportArchiveEntry _primaryEntry;
    private readonly List<ReportArchiveEntry> _candidates;
    private readonly ReportDiffService _diffService = new();

    public ReportDiffWindow(ILocalizer loc, ReportArchiveEntry primaryEntry, IReadOnlyList<ReportArchiveEntry> allEntries)
    {
        _loc = loc;
        _primaryEntry = primaryEntry;
        _candidates = allEntries
            .Where(e => !e.Id.Equals(primaryEntry.Id, StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrWhiteSpace(e.JsonPath) &&
                        File.Exists(e.JsonPath))
            .ToList();

        InitializeComponent();
        Rect workArea = SystemParameters.WorkArea;
        if (workArea.Height > 0 && Height > workArea.Height - 24) Height = Math.Max(MinHeight, workArea.Height - 24);
        if (workArea.Width > 0 && Width > workArea.Width - 24) Width = Math.Max(MinWidth, workArea.Width - 24);
        ThemeManager.AttachTitleBarTheme(this);

        Title = _loc.Get("diff.title");
        TxtDiffTitle.Text = _loc.Get("diff.title");
        TxtDiffSubtitle.Text = _loc.Get("center.compareHint");
        TxtSelectOther.Text = _loc.Get("diff.selectOther");
        TxtBaselineLabel.Text = _loc.Get("diff.baseline");
        TxtCurrentLabel.Text = _loc.Get("diff.current");
        ColCategory.Header = _loc.Get("diff.col.category");
        ColField.Header = _loc.Get("diff.col.field");
        ColBaseline.Header = _loc.Get("diff.col.baseline");
        ColCurrent.Header = _loc.Get("diff.col.current");
        ColDelta.Header = _loc.Get("diff.col.delta");
        TxtNoDiff.Text = _loc.Get("diff.noDiff");
        BtnClose.Content = _loc.Get("about.close");

        foreach (ReportArchiveEntry entry in _candidates)
        {
            CmbCompareTarget.Items.Add(new ComboBoxItem
            {
                Content = $"{entry.DisplayName} ({entry.CreatedAt.ToLocalTime():yyyy-MM-dd HH:mm})",
                Tag = entry
            });
        }

        if (CmbCompareTarget.Items.Count > 0)
        {
            // Prefer comparing against another report of the same mode (e.g. older Advanced vs newer Advanced)
            int preferredIdx = _candidates.FindIndex(c => c.Mode == _primaryEntry.Mode);
            CmbCompareTarget.SelectedIndex = preferredIdx >= 0 ? preferredIdx : 0;
        }
        else
        {
            TxtSummaryStrip.Text = _loc.Get("center.compareNoJson");
            TxtNoDiff.Text = _loc.Get("center.compareNoJson");
            TxtNoDiff.Visibility = Visibility.Visible;
        }
    }

    private void OnTargetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CmbCompareTarget.SelectedItem is not ComboBoxItem { Tag: ReportArchiveEntry other })
        {
            return;
        }

        try
        {
            ReportDiffResult diff = _diffService.CompareFiles(_primaryEntry.JsonPath, other.JsonPath, _loc);
            RenderDiff(diff);
        }
        catch (Exception ex)
        {
            App.Logger.Warning("ReportDiff", $"Diff comparison failed: {ex.GetType().Name}");
            TxtBaselineValue.Text = "—";
            TxtCurrentValue.Text = "—";
            TxtSummaryStrip.Text = _loc.Get("center.compareNoJson");
            TxtNoDiff.Text = _loc.Get("center.compareNoJson");
            ListDiffItems.ItemsSource = null;
            TxtNoDiff.Visibility = Visibility.Visible;
        }
    }

    private void RenderDiff(ReportDiffResult diff)
    {
        TxtBaselineValue.Text = $"{diff.BaselineName}  ·  {diff.BaselineComputer}  ·  {diff.BaselineDate.ToLocalTime():yyyy-MM-dd HH:mm}";
        TxtCurrentValue.Text = $"{diff.CurrentName}  ·  {diff.CurrentComputer}  ·  {diff.CurrentDate.ToLocalTime():yyyy-MM-dd HH:mm}";
        TxtSummaryStrip.Text = _loc.Format(
            "diff.summary",
            diff.TotalDifferences,
            diff.ImprovedCount,
            diff.RegressedCount,
            diff.ChangedCount,
            diff.AddedCount + diff.RemovedCount);

        var rows = diff.Items.Select(item =>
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
                Category = item.Category,
                Field = item.Field,
                BaselineValue = item.BaselineValue,
                CurrentValue = item.CurrentValue,
                DeltaText = item.DeltaText,
                BadgeBg = (TryFindResource(bgKey) as Brush) ?? Brushes.LightGray,
                BadgeFg = (TryFindResource(fgKey) as Brush) ?? Brushes.Black
            };
        }).ToList();

        ListDiffItems.ItemsSource = rows;
        TxtNoDiff.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private sealed class DiffRowViewModel
    {
        public required string Category { get; init; }
        public required string Field { get; init; }
        public required string BaselineValue { get; init; }
        public required string CurrentValue { get; init; }
        public required string DeltaText { get; init; }
        public required Brush BadgeBg { get; init; }
        public required Brush BadgeFg { get; init; }
    }
}
