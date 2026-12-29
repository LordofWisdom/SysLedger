using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Input;
using ITDeviceReporting.App.Controls;
using ITDeviceReporting.Core.Handover;
using ITDeviceReporting.Core.Inventory;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.DataCollection;
using ITDeviceReporting.Reporting;
using ITDeviceReporting.Security;
using Microsoft.Win32;

namespace ITDeviceReporting.App.ViewModels;

/// <summary>The saved reports: list, search, preview and what can be done with them.</summary>
public sealed partial class MainViewModel
{
    private readonly ReportArchiveService _archive = new(App.Logger);
    private List<ReportArchiveEntry> _entries = [];
    private List<ReportItem> _items = [];
    private bool? _hasTwoToCompare;
    private string? _ownAlias;
    private readonly HashSet<string> _checkedIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FullDeviceReport?> _read = new(StringComparer.OrdinalIgnoreCase);
    private ReportMode? _filter;
    private bool _isBuilding;

    public ObservableCollection<ReportItem> Reports { get; } = [];

    /// <summary>The same list, grouped by day.</summary>
    public ICollectionView ReportsView { get; }

    public IReadOnlyList<FilterChoice> Filters { get; private set; } = [];
    public int ReportCount => _entries.Count;
    public string ReportCountText => _loc.Format("main.reportCount", _entries.Count);
    public bool HasReports => _entries.Count > 0;
    public bool HasMatches => Reports.Count > 0;
    public string EmptyTitle => _loc.Get(HasReports ? "center.noMatchTitle" : "center.emptyTitle");
    public string EmptyText => _loc.Get(HasReports ? "center.noMatchDesc" : "center.emptyDesc");
    public string EmptyAction => _loc.Get(HasReports ? "center.clearSearch" : "result.newReport");

    /// <summary>What the newest report of this computer says; null while there is none. The list can hold reports of other computers.</summary>
    public DeviceCard? ThisDevice { get; private set; }

    public bool HasThisDevice => ThisDevice is not null;

    /// <summary>The newest reports, whatever is searched.</summary>
    public IReadOnlyList<ReportItem> Recent { get; private set; } = [];

    private string _search = string.Empty;

    public string Search
    {
        get => _search;
        set
        {
            if (!Set(ref _search, value ?? string.Empty)) return;
            BuildList();
        }
    }

    private ReportItem? _selected;

    public ReportItem? Selected
    {
        get => _selected;
        set
        {
            // A list that is filled again drops its selection for a moment
            if (_isBuilding || !Set(ref _selected, value)) return;
            OnSelected();
        }
    }

    public DeviceCard? SelectedDevice { get; private set; }

    private ReportArchiveEntry? _preview;

    /// <summary>The report in the preview. Null lets go of its files.</summary>
    public ReportArchiveEntry? Preview
    {
        get => _preview;
        private set => Set(ref _preview, value);
    }

    public ICommand OpenCommand { get; private set; } = null!;
    public ICommand OpenHtmlCommand { get; private set; } = null!;
    public ICommand ShareCommand { get; private set; } = null!;
    public ICommand CopyCommand { get; private set; } = null!;
    public ICommand ShowCommand { get; private set; } = null!;
    public ICommand RenameCommand { get; private set; } = null!;
    public ICommand ExportCommand { get; private set; } = null!;
    public ICommand DeleteCommand { get; private set; } = null!;
    public ICommand CompareCommand { get; private set; } = null!;
    public ICommand HandoverCommand { get; private set; } = null!;
    public ICommand FolderCommand { get; private set; } = null!;
    public ICommand RefreshCommand { get; private set; } = null!;
    public ICommand ClearSearchCommand { get; private set; } = null!;
    public ICommand EmptyCommand { get; private set; } = null!;
    public ICommand CheckAllCommand { get; private set; } = null!;
    public ICommand DeleteCheckedCommand { get; private set; } = null!;
    public ICommand CompareCheckedCommand { get; private set; } = null!;
    public ICommand InventoryCommand { get; private set; } = null!;
    public ICommand ZoomInCommand { get; private set; } = null!;
    public ICommand ZoomOutCommand { get; private set; } = null!;
    public ICommand ZoomResetCommand { get; private set; } = null!;

    /// <summary>A command on a card names its report; without one it is the selected report.</summary>
    private ReportItem? Target(object? parameter) => parameter as ReportItem ?? Selected;

    private void CreateReportCommands()
    {
        Command For(Action<ReportItem> run, Func<ReportItem, bool>? possible = null) => new(
            p => { if (Target(p) is { } item) run(item); },
            p => !IsRunning && Target(p) is { } item && (possible?.Invoke(item) ?? true));

        OpenCommand = For(Open, item => item.HasPdf || item.HasHtml);
        OpenHtmlCommand = For(item => OpenFile(item.Entry.HtmlPath, ".html"), item => item.HasHtml);
        ShareCommand = For(item => Share(item.Entry), item => item.HasPdf || item.HasHtml);
        CopyCommand = For(item => _ = CopyAsync(item.Entry), item => item.HasPdf || item.HasHtml);
        ShowCommand = For(item => ShowInList(item.Entry.Id));
        RenameCommand = For(item => _ = RenameAsync(item));
        ExportCommand = For(Export);
        DeleteCommand = For(item => _ = DeleteAsync(item));
        CompareCommand = For(Compare, item => item.HasJson && HasTwoToCompare);
        HandoverCommand = For(item => OpenHandover(ReadReport(item.Entry), item.HasJson), item => item.HasJson);
        FolderCommand = For(ShowInFolder);
        RefreshCommand = new Command(() => Reload(), () => !IsRunning);
        ClearSearchCommand = new Command(ClearSearch);
        EmptyCommand = new Command(() => { if (HasReports) ClearSearch(); else ShowHome(); });
        CheckAllCommand = new Command(CheckAll, () => !IsRunning && Reports.Count > 0);
        DeleteCheckedCommand = new Command(() => _ = DeleteCheckedAsync(), () => !IsRunning && CheckedCount > 0);
        CompareCheckedCommand = new Command(CompareChecked, () => !IsRunning && CanCompareChecked);
        InventoryCommand = new Command(ExportInventory, () => !IsRunning && CheckedCount > 0);
        ZoomInCommand = new Command(() => PreviewZoom += ZoomStep, () => PreviewZoom < MostZoom);
        ZoomOutCommand = new Command(() => PreviewZoom -= ZoomStep, () => PreviewZoom > LeastZoom);
        ZoomResetCommand = new Command(() => PreviewZoom = 1);
    }

    private const double LeastZoom = 0.5;
    private const double MostZoom = 2;
    private const double ZoomStep = 0.15;
    private double _previewZoom = 1;

    public double PreviewZoom
    {
        get => _previewZoom;
        set
        {
            if (Set(ref _previewZoom, Math.Round(Math.Clamp(value, LeastZoom, MostZoom), 2))) Changed(nameof(PreviewZoomText));
        }
    }

    public string PreviewZoomText => _loc.Format("main.percent", (int)Math.Round(PreviewZoom * 100));

    private bool _previewsWebPage;

    /// <summary>The preview shows the web page of the report instead of the PDF.</summary>
    public bool PreviewsWebPage
    {
        get => _previewsWebPage;
        set
        {
            if (Set(ref _previewsWebPage, value)) Changed(nameof(PreviewsPdf));
        }
    }

    public bool PreviewsPdf
    {
        get => !PreviewsWebPage;
        set => PreviewsWebPage = !value;
    }

    /// <summary>Asked after every click, and the folder can be on a server, so the files are looked up once per list.</summary>
    private bool HasTwoToCompare => _hasTwoToCompare ??= _entries.Where(e => File.Exists(e.JsonPath)).Take(2).Count() == 2;

    /// <summary>
    /// Reads the list from the folder again. When its server is gone the list stays: an empty one would look as if the
    /// reports were lost.
    /// </summary>
    public void Reload(string? select = null)
    {
        if (NetworkFolder.IsOnNetwork(OutputDirectory) && !NetworkFolder.Exists(OutputDirectory))
        {
            _toastTimer.Stop();
            ToastIsError = true;
            Toast = _loc.Format("main.listIsOld", OutputDirectory);
            return;
        }

        _read.Clear();
        _hasTwoToCompare = null;
        _entries = string.IsNullOrWhiteSpace(OutputDirectory) ? [] : _archive.LoadIndex(OutputDirectory).Reports;
        CreateItems();
        BuildList(select);
    }

    /// <summary>Looks up the files of every report, which takes time on a server: once per list, not with every letter of a search.</summary>
    private void CreateItems()
    {
        _checkedIds.IntersectWith(_entries.Select(e => e.Id));
        _items = _entries.OrderByDescending(e => e.CreatedAt)
            .Select(e => new ReportItem(e, _loc, DateTime.Now, _checkedIds.Contains(e.Id), OnChecked)).ToList();
        Recent = _items.Take(5).ToList();
        for (int i = 0; i < Recent.Count; i++) Recent[i].StartsDay = i == 0 || Recent[i].DayGroup != Recent[i - 1].DayGroup;
        ThisDevice = FindThisDevice();
    }

    private DeviceCard? FindThisDevice()
    {
        FullDeviceReport? report = _entries.Where(e => IsThisComputer(e.ComputerName)).OrderByDescending(e => e.CreatedAt).Take(5)
            .Select(ReadReport).FirstOrDefault(r => r is not null);
        return report is null ? null : new DeviceCard(report, _loc);
    }

    /// <summary>By its name, or by the alias it has in reports with hidden identity.</summary>
    private bool IsThisComputer(string name)
    {
        if (name.Equals(Live.Name, StringComparison.OrdinalIgnoreCase)) return true;
        if (!name.StartsWith(SensitiveDataMasker.HostAliasPrefix, StringComparison.Ordinal)) return false;
        _ownAlias ??= SensitiveDataMasker.BuildHostAlias(Live.Name, MaskAliasKeyStore.GetOrCreate());
        return name == _ownAlias;
    }

    private void BuildList(string? select = null)
    {
        string? keep = select ?? _selected?.Entry.Id;

        // A new report must be visible, whatever was searched before
        if (select is not null && _entries.Any(e => e.Id == select) && (_search.Length > 0 || _filter is not null))
        {
            _search = string.Empty;
            _filter = null;
            Changed(nameof(Search));
        }

        Filters = BuildFilters();

        string query = _search.Trim();
        _isBuilding = true;
        Reports.Clear();
        foreach (ReportItem item in _items.Where(i => (_filter is null || i.Entry.Mode == _filter) && Finds(i, query))) Reports.Add(item);
        _isBuilding = false;

        ReportItem? next = Reports.FirstOrDefault(i => i.Entry.Id == keep) ?? Reports.FirstOrDefault();
        _selected = next;
        OnSelected();
        OnChecked();
        Changed(string.Empty);
        CommandManager.InvalidateRequerySuggested();
    }

    private static bool Finds(ReportItem item, string query) => query.Length == 0 ||
        new[] { item.Name, item.Device, item.ModeText, item.DayText }.Any(text => text.Contains(query, StringComparison.CurrentCultureIgnoreCase));

    private List<FilterChoice> BuildFilters()
    {
        FilterChoice Choice(ReportMode? mode, string icon, string title) =>
            new(mode, icon, title, mode is null ? _items.Count : _items.Count(i => i.Entry.Mode == mode), _filter == mode, OnFilterChosen);
        return
        [
            Choice(null, "grid", _loc.Get("main.filter.all")),
            Choice(ReportMode.Standard, "docs", _loc.Get("center.mode.standard")),
            Choice(ReportMode.Advanced, "pulse", _loc.Get("center.mode.advanced")),
            Choice(ReportMode.OnePageSummary, "page", _loc.Get("center.mode.onePage")),
        ];
    }

    private void OnFilterChosen(FilterChoice choice)
    {
        if (_filter == choice.Mode) return;
        _filter = choice.Mode;
        BuildList();
    }

    private void ClearSearch()
    {
        _search = string.Empty;
        _filter = null;
        BuildList();
        SearchRequested?.Invoke();
    }

    private void OnSelected()
    {
        FullDeviceReport? report = _selected is null ? null : ReadReport(_selected.Entry);
        SelectedDevice = report is null ? null : new DeviceCard(report, _loc);
        Preview = _selected?.Entry;
        Changed(nameof(Selected));
        Changed(nameof(SelectedDevice));
    }

    private void ShowInList(string id)
    {
        if (Reports.All(r => r.Entry.Id != id)) BuildList(id);
        if (Reports.FirstOrDefault(r => r.Entry.Id == id) is { } item) Selected = item;
        Page = "Reports";
    }

    private FullDeviceReport? ReadReport(ReportArchiveEntry entry)
    {
        if (_read.TryGetValue(entry.Id, out FullDeviceReport? report)) return report;
        try
        {
            report = NetworkFolder.Ask(OutputDirectory, () => PathSecurity.IsAllowedReportFilePath(OutputDirectory, entry.JsonPath, ".json")
                ? ReportDiffService.TryLoadJsonReport(entry.JsonPath, App.Logger)
                : null);
        }
        catch (IOException)
        {
            // The server is gone for now, so nothing is remembered about the report
            return null;
        }

        _read[entry.Id] = report;
        return report;
    }

    private ReportArchiveEntry? EntryOf(FullDeviceReport? report) => report is null ? null :
        _entries.FirstOrDefault(e => e.Id == report.Files.ReportId) ?? new ReportArchiveEntry
        {
            Id = report.Files.ReportId,
            DisplayName = report.Files.BaseFileName,
            PdfPath = report.Files.PdfPath,
            HtmlPath = report.Files.HtmlPath,
            JsonPath = report.Files.JsonPath,
        };

    // One report -------------------------------------------------------------------------------------------------

    private void Open(ReportItem item)
    {
        if (item.HasPdf) OpenFile(item.Entry.PdfPath, ".pdf");
        else OpenFile(item.Entry.HtmlPath, ".html");
    }

    private void OpenFile(string path, string extension)
    {
        // The list is a file that anybody could change, so only files inside the report folder are opened
        if (PathSecurity.IsAllowedReportFilePath(OutputDirectory, path, extension))
        {
            ShellLauncher.Open(path);
            return;
        }

        Inform("center.title", "center.missingFileWarn", DialogKind.Warning);
        Reload();
    }

    private void Share(ReportArchiveEntry? entry)
    {
        if (!ShareReportWindow.ShowFor(OwnerElement, _loc, entry, OutputDirectory)) Reload();
    }

    private async Task CopyAsync(ReportArchiveEntry? entry)
    {
        if (ShareReportWindow.ShareableFile(entry, OutputDirectory) is not { } file)
        {
            Say("center.missingFileWarn", isError: true);
            return;
        }

        bool copied = await ShareReportWindow.CopyAsync(file);
        Say(copied ? "share.copy.done" : "share.copy.failed", !copied);
    }

    private void ShowInFolder(ReportItem item)
    {
        string? file = new[] { (item.Entry.PdfPath, ".pdf"), (item.Entry.HtmlPath, ".html") }
            .Where(f => PathSecurity.IsAllowedReportFilePath(OutputDirectory, f.Item1, f.Item2))
            .Select(f => f.Item1).FirstOrDefault();
        if (file is null || !ShellLauncher.ShowInFolder(file)) OpenArchive();
    }

    private async Task RenameAsync(ReportItem item)
    {
        var dialog = new RenameReportDialog(_loc, item.Name) { Owner = Owner };
        if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.NewDisplayName)) return;
        await LetGoAsync();
        try
        {
            ReportArchiveEntry? renamed = _archive.RenameReport(OutputDirectory, item.Entry.Id, dialog.NewDisplayName);
            if (renamed is null) Inform("center.renameTitle", "settings.invalidPath", DialogKind.Warning);
            Reload(renamed?.Id);
            if (renamed is not null) FollowRenamed(renamed);
        }
        catch (Exception ex)
        {
            App.Logger.Error("ReportCenter", "Failed to rename archived report.", ex);
            Reload();
            Inform("center.renameTitle", "error.unexpectedMessage", DialogKind.Warning);
        }
    }

    /// <summary>The finished report on screen keeps the names of its files.</summary>
    private void FollowRenamed(ReportArchiveEntry renamed)
    {
        if (_lastReport?.Files is not { } files || files.ReportId != renamed.Id) return;
        files.BaseFileName = renamed.DisplayName;
        files.PdfPath = renamed.PdfPath;
        files.HtmlPath = renamed.HtmlPath;
        files.DocxPath = renamed.DocxPath;
        files.CsvPath = renamed.CsvPath;
        files.JsonPath = renamed.JsonPath;
        FillResult();
    }

    private void Export(ReportItem item)
    {
        var dialog = new OpenFolderDialog { Title = _loc.Get("center.action.export"), InitialDirectory = ElevationHelper.ResolveDefaultDesktopDirectory() };
        if (dialog.ShowDialog(Owner) != true || string.IsNullOrWhiteSpace(dialog.FolderName)) return;
        try
        {
            int copied = _archive.ExportReport(item.Entry, dialog.FolderName);
            if (copied == 0)
            {
                Inform("center.action.export", "center.missingFileWarn", DialogKind.Warning);
                Reload();
                return;
            }

            AppDialog.Inform(OwnerElement, _loc, _loc.Get("center.action.export"), _loc.Format("center.exportSuccess", copied), DialogKind.Success);
        }
        catch (Exception ex)
        {
            App.Logger.Error("ReportCenter", "Failed to export archived report.", ex);
            Inform("center.action.export", "error.outputNotWritable", DialogKind.Warning);
        }
    }

    private async Task DeleteAsync(ReportItem item)
    {
        if (!AppDialog.Confirm(OwnerElement, _loc, _loc.Get("center.deleteConfirmTitle"), _loc.Format("center.deleteConfirmMsg", item.Name), _loc.Get("center.deleteConfirmAction"), DialogKind.Danger)) return;
        await LetGoAsync();
        try
        {
            bool deleted = _archive.DeleteReport(OutputDirectory, item.Entry.Id);
            Reload(deleted ? null : item.Entry.Id);
            // Another window or computer may have deleted it before
            if (_entries.All(e => e.Id != item.Entry.Id)) ForgetDeleted();
            else Inform("center.deleteConfirmTitle", "center.deleteInUse", DialogKind.Warning);
        }
        catch (Exception ex)
        {
            App.Logger.Error("ReportCenter", "Failed to delete archived report.", ex);
            Reload();
            Inform("center.deleteConfirmTitle", "error.unexpectedMessage", DialogKind.Warning);
        }
    }

    private void Compare(ReportItem item) =>
        new ReportDiffWindow(_loc, item.Entry, _entries) { Owner = Owner }.ShowDialog();

    private void OpenHandover(FullDeviceReport? report, bool hasJson)
    {
        string? reason = HandoverFormRules.BlockReason(report, hasJson && report is not null);
        if (reason is not null || report is null)
        {
            Inform("center.action.handover", reason ?? HandoverFormRules.MissingJsonKey);
            return;
        }

        new HandoverFormWindow(_loc, _prefs, report, OutputDirectory) { Owner = Owner }.ShowDialog();
    }

    /// <summary>The preview keeps a file open; it needs a moment to close it.</summary>
    private async Task LetGoAsync()
    {
        Preview = null;
        await Task.Delay(150);
    }

    /// <summary>A result whose report was deleted must not stay on screen.</summary>
    private void ForgetDeleted()
    {
        if (_lastReport is null || _entries.Any(e => e.Id == _lastReport.Files.ReportId)) return;
        _lastReport = null;
        ResultDevice = null;
        ShowsResult = false;
        Changed(string.Empty);
    }

    // Several reports --------------------------------------------------------------------------------------------

    private List<ReportItem> Checked => Reports.Where(r => r.IsChecked).ToList();
    public int CheckedCount => Reports.Count(r => r.IsChecked);
    public bool HasChecked => CheckedCount > 0;
    public string CheckedText => _loc.Format("center.bulk.selectedCount", CheckedCount);
    public bool CanCompareChecked => CheckedCount == 2 && Checked.All(r => r.HasJson);
    public bool AllChecked => Reports.Count > 0 && CheckedCount == Reports.Count;
    public string CheckAllText => _loc.Get(AllChecked ? "center.bulk.clearSelection" : "center.bulk.selectAll");

    private void OnChecked()
    {
        if (_isBuilding) return;
        foreach (ReportItem item in Reports)
        {
            if (item.IsChecked) _checkedIds.Add(item.Entry.Id);
            else _checkedIds.Remove(item.Entry.Id);
        }

        foreach (string name in new[] { nameof(CheckedCount), nameof(HasChecked), nameof(CheckedText), nameof(CanCompareChecked), nameof(AllChecked), nameof(CheckAllText) }) Changed(name);
        CommandManager.InvalidateRequerySuggested();
    }

    private void CheckAll()
    {
        bool check = !AllChecked;
        foreach (ReportItem item in Reports) item.IsChecked = check;
    }

    private void CompareChecked()
    {
        List<ReportItem> two = Checked;
        if (two.Count == 2) new ReportDiffWindow(_loc, two[0].Entry, _entries, two[1].Entry) { Owner = Owner }.ShowDialog();
    }

    private async Task DeleteCheckedAsync()
    {
        // Only what is visible: a report hidden by the search is never deleted unnoticed
        List<ReportItem> targets = Checked;
        if (targets.Count == 0) return;
        bool all = targets.Count == _entries.Count && targets.Count > 1;
        string names = string.Join("\n• ", targets.Take(5).Select(t => t.Name)) + (targets.Count > 5 ? $"\n• (+{targets.Count - 5} ...)" : string.Empty);
        string message = _loc.Format(all ? "center.bulk.deleteAllConfirmMsg" : "center.bulk.deleteConfirmMsg", targets.Count, names);
        if (!AppDialog.Confirm(OwnerElement, _loc, _loc.Get("center.bulk.deleteConfirmTitle"), message, _loc.Format("center.bulk.deleteConfirmAction", targets.Count), DialogKind.Danger)) return;

        await LetGoAsync();
        try
        {
            (int deleted, int missing, int inUse) = _archive.DeleteReports(OutputDirectory, targets.Select(t => t.Entry.Id));
            Reload();
            ForgetDeleted();
            string? note = inUse > 0 ? _loc.Format("center.bulk.deleteInUse", deleted, inUse)
                : deleted == 0 ? _loc.Get("center.bulk.deleteNoneFound")
                : missing > 0 ? _loc.Format("center.bulk.deletePartial", deleted, missing)
                : null;
            if (note is not null) AppDialog.Inform(OwnerElement, _loc, _loc.Get("center.bulk.deleteConfirmTitle"), note, inUse > 0 ? DialogKind.Warning : DialogKind.Info);
        }
        catch (Exception ex)
        {
            App.Logger.Error("ReportCenter", "Failed to bulk delete archived reports.", ex);
            Reload();
            Inform("center.bulk.deleteConfirmTitle", "center.bulk.deleteFailed", DialogKind.Warning);
        }
    }

    private void ExportInventory()
    {
        List<ReportItem> selected = Checked;
        var dialog = new InventoryExportDialog(_loc, selected.Count) { Owner = Owner };
        if (selected.Count == 0 || dialog.ShowDialog() != true) return;

        string? last = _prefs.LastInventoryExportFolder;
        var folder = new OpenFolderDialog
        {
            Title = _loc.Get("inventory.ui.title"),
            InitialDirectory = last is not null && NetworkFolder.Exists(last) ? last : ElevationHelper.ResolveDefaultDesktopDirectory(),
        };
        if (folder.ShowDialog(Owner) != true || string.IsNullOrWhiteSpace(folder.FolderName)) return;

        List<FullDeviceReport> reports = selected.Select(r => ReadReport(r.Entry)).OfType<FullDeviceReport>().ToList();
        if (reports.Count == 0)
        {
            Inform("inventory.ui.title", "inventory.ui.noReports", DialogKind.Warning);
            return;
        }

        try
        {
            string output = NetworkFolder.Validate(folder.FolderName);
            InventoryExportResult result = InventoryExporter.Export(reports, output, dialog.SelectedFormat);
            _prefs.LastInventoryExportFolder = output;
            _prefs.Save();

            string files = string.Join(Environment.NewLine, new[] { result.SnipeItCsvPath, result.JsonPath }.Where(p => !string.IsNullOrEmpty(p)).Select(Path.GetFileName));
            string message = _loc.Format("inventory.ui.success", result.DeviceCount, files);
            int skipped = selected.Count - reports.Count;
            if (skipped > 0) message = _loc.Format("inventory.ui.skipped", skipped) + Environment.NewLine + Environment.NewLine + message;
            if (AppDialog.Confirm(OwnerElement, _loc, _loc.Get("inventory.ui.title"), message, _loc.Get("settings.openFolder"), DialogKind.Success)) ShellLauncher.Open(output);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or Win32Exception)
        {
            App.Logger.Error("ReportCenter", "Inventory export failed.", ex);
            Inform("inventory.ui.title", "inventory.ui.failed", DialogKind.Warning);
        }
    }
}
