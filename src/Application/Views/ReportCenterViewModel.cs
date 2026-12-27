using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.App.Views;

/// <summary>
/// Lightweight ViewModel separating Report Center archive projection, filtering, multi-select state,
/// format pills, and status badge logic from WPF WebView2 and dialog code-behind.
/// </summary>
public sealed class ReportCenterViewModel
{
    private readonly ReportArchiveService _archiveService = new(App.Logger);
    private List<ReportArchiveEntry> _allEntries = [];

    public IReadOnlyList<ReportArchiveEntry> AllEntries => _allEntries;
    public int Count => _allEntries.Count;

    public int JsonCapableCount => _allEntries.Count(r => !string.IsNullOrWhiteSpace(r.JsonPath) && File.Exists(r.JsonPath));

    public void Reload(string outputDirectory)
    {
        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            _allEntries = [];
            return;
        }

        _allEntries = _archiveService.LoadIndex(outputDirectory).Reports;
    }

    public List<ArchiveListItemViewModel> BuildFilteredItems(
        string query,
        ILocalizer loc,
        FrameworkElement resourceScope,
        ISet<string>? checkedIds = null)
    {
        string q = (query ?? string.Empty).Trim();

        return _allEntries.Where(e =>
            string.IsNullOrWhiteSpace(q) ||
            e.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            e.ComputerName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            e.Mode.ToString().Contains(q, StringComparison.OrdinalIgnoreCase) ||
            GetModeDisplay(e.Mode, loc).Contains(q, StringComparison.OrdinalIgnoreCase))
            .Select(e => ProjectItem(e, loc, resourceScope, checkedIds?.Contains(e.Id) == true))
            .ToList();
    }

    public ReportArchiveEntry? Rename(string outputDirectory, string reportId, string newName) =>
        _archiveService.RenameReport(outputDirectory, reportId, newName);

    public int Export(ReportArchiveEntry entry, string destinationFolder) =>
        _archiveService.ExportReport(entry, destinationFolder);

    public bool Delete(string outputDirectory, string reportId) =>
        _archiveService.DeleteReport(outputDirectory, reportId);

    public (int DeletedCount, int NotFoundCount, int InUseCount) DeleteBatch(string outputDirectory, IEnumerable<string> reportIds) =>
        _archiveService.DeleteReports(outputDirectory, reportIds);

    private static ArchiveListItemViewModel ProjectItem(
        ReportArchiveEntry entry,
        ILocalizer loc,
        FrameworkElement scope,
        bool isChecked)
    {
        ReportArchiveStatus status = entry.ResolveStatus();
        string statusLabel = status switch
        {
            ReportArchiveStatus.Available => loc.Get("center.status.available"),
            ReportArchiveStatus.Partial => loc.Get("center.status.partial"),
            _ => loc.Get("center.status.missing")
        };

        string bgKey = status switch
        {
            ReportArchiveStatus.Available => "BadgeGreenBgBrush",
            ReportArchiveStatus.Partial => "BadgeAmberBgBrush",
            _ => "BadgeRedBgBrush"
        };
        string fgKey = status switch
        {
            ReportArchiveStatus.Available => "BadgeGreenFgBrush",
            ReportArchiveStatus.Partial => "BadgeAmberFgBrush",
            _ => "BadgeRedFgBrush"
        };

        string modeBgKey = entry.Mode switch
        {
            ReportMode.OnePageSummary => "BadgeBlueBgBrush",
            ReportMode.Advanced => "BadgeGreenBgBrush",
            _ => "BadgePurpleBgBrush"
        };
        string modeFgKey = entry.Mode switch
        {
            ReportMode.OnePageSummary => "BadgeBlueFgBrush",
            ReportMode.Advanced => "BadgeGreenFgBrush",
            _ => "BadgePurpleFgBrush"
        };

        string modeDisplay = GetModeDisplay(entry.Mode, loc);
        string date = entry.CreatedAt.ToLocalTime().ToString("g", CultureInfo.GetCultureInfo(loc.LanguageCode));

        return new ArchiveListItemViewModel
        {
            Entry = entry,
            DisplayName = entry.DisplayName,
            DeviceName = entry.ComputerName,
            ModeLabel = modeDisplay,
            ModeBg = (scope.TryFindResource(modeBgKey) as Brush) ?? Brushes.LightBlue,
            ModeFg = (scope.TryFindResource(modeFgKey) as Brush) ?? Brushes.DarkBlue,
            DeviceAndTypeText = $"{entry.ComputerName} · {modeDisplay}",
            DateText = date,
            FormatsText = entry.FormatSummary,
            AccessibleName = $"{entry.DisplayName}, {modeDisplay}, {date}, {statusLabel}",
            StatusVisibility = status == ReportArchiveStatus.Available ? Visibility.Collapsed : Visibility.Visible,
            StatusLabel = statusLabel,
            StatusBg = (scope.TryFindResource(bgKey) as Brush) ?? Brushes.LightGreen,
            StatusFg = (scope.TryFindResource(fgKey) as Brush) ?? Brushes.DarkGreen,
            LocationTooltip = !string.IsNullOrWhiteSpace(entry.PdfPath) ? entry.PdfPath
                : (!string.IsNullOrWhiteSpace(entry.HtmlPath) ? entry.HtmlPath : entry.OutputDirectory),
            IsChecked = isChecked
        };
    }

    private static string GetModeDisplay(ReportMode mode, ILocalizer loc) => mode switch
    {
        ReportMode.OnePageSummary => loc.Get("center.mode.onePage"),
        ReportMode.Advanced => loc.Get("center.mode.advanced"),
        _ => loc.Get("center.mode.standard")
    };
}

public sealed class ArchiveListItemViewModel : INotifyPropertyChanged
{
    private bool _isChecked;

    public required ReportArchiveEntry Entry { get; init; }
    public required string DisplayName { get; init; }
    public required string DeviceName { get; init; }
    public required string ModeLabel { get; init; }
    public required Brush ModeBg { get; init; }
    public required Brush ModeFg { get; init; }
    public required string DeviceAndTypeText { get; init; }
    public required string DateText { get; init; }
    public required string FormatsText { get; init; }

    /// <summary>What a screen reader says for the row.</summary>
    public required string AccessibleName { get; init; }

    /// <summary>A label only where something is wrong: "Ready" on every row says nothing.</summary>
    public required Visibility StatusVisibility { get; init; }

    public required string StatusLabel { get; init; }
    public required Brush StatusBg { get; init; }
    public required Brush StatusFg { get; init; }
    public required string LocationTooltip { get; init; }

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (_isChecked == value) return;
            _isChecked = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
