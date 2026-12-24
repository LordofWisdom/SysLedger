using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ITDeviceReporting.Core.Handover;
using ITDeviceReporting.Core.Inventory;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.DataCollection;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using ITDeviceReporting.Security;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace ITDeviceReporting.App.Views;

public partial class ReportCenterView : UserControl, IDisposable
{
    private readonly ReportCenterViewModel _vm = new();
    private readonly HashSet<string> _checkedReportIds = new(StringComparer.OrdinalIgnoreCase);
    private List<ArchiveListItemViewModel> _currentItems = [];
    private ILocalizer? _loc;
    private UserPreferences? _prefs;
    private readonly Dictionary<string, string?> _handoverBlockCache = new(StringComparer.OrdinalIgnoreCase);
    private string _outputDirectory = string.Empty;
    private ReportArchiveEntry? _selectedArchiveEntry;
    private string? _allowedPreviewUri;
    private bool _previewPreferPdf = true;
    private bool _webViewInitialized;
    private bool _webViewFailed;
    private Task? _webViewInitTask;
    private double _zoomFactor = 1.0;
    private bool _isActive;
    private bool _disposed;
    private int _previewLoadSeq;
    private bool _isBulkDeleting;

    public int ArchiveCount => _vm.Count;
    public ReportArchiveEntry? LatestEntry => _vm.AllEntries.MaxBy(e => e.CreatedAt);
    public event Action<int>? ArchiveCountChanged;
    public event Action<IReadOnlyCollection<string>>? ReportsDeleted;
    public event Action? NewReportRequested;

    public ReportCenterView()
    {
        InitializeComponent();
    }

    public void Initialize(ILocalizer localizer, string outputDirectory, UserPreferences? preferences = null)
    {
        _loc = localizer;
        _prefs = preferences;
        _outputDirectory = outputDirectory;
        ApplyLocalization();
        RefreshArchiveList();
    }

    public void UpdateOutputDirectory(string outputDirectory)
    {
        _outputDirectory = outputDirectory;
        RefreshArchiveList();
    }

    public void SetActive(bool active) => _isActive = active;

    public void FocusSearchBox()
    {
        TxtSearchReports.Focus();
        if (TxtSearchReports.Text.Length > 0)
        {
            TxtSearchReports.CaretIndex = TxtSearchReports.Text.Length;
            TxtSearchReports.SelectionLength = 0;
        }
        else
        {
            TxtSearchReports.CaretIndex = 0;
            TxtSearchReports.SelectionLength = 0;
        }
        UpdateSearchPlaceholderState();
    }

    private void UpdateSearchPlaceholderState()
    {
        bool hasText = !string.IsNullOrEmpty(TxtSearchReports.Text);
        bool isFocused = TxtSearchReports.IsKeyboardFocused;
        // Standard Fluent search UX: keep subtle dimmed placeholder when empty+focused; hide immediately once user types
        TxtSearchPlaceholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
        TxtSearchPlaceholder.Opacity = isFocused ? 0.50 : 0.85;
        BtnClearSearch.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSearchGotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(TxtSearchReports.Text))
        {
            TxtSearchReports.SelectionLength = 0;
            TxtSearchReports.CaretIndex = 0;
        }
        UpdateSearchPlaceholderState();
    }

    private void OnSearchLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        UpdateSearchPlaceholderState();
    }

    private void OnSearchPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!TxtSearchReports.IsKeyboardFocused)
        {
            TxtSearchReports.Focus();
            if (string.IsNullOrEmpty(TxtSearchReports.Text))
            {
                TxtSearchReports.CaretIndex = 0;
                TxtSearchReports.SelectionLength = 0;
                e.Handled = true;
            }
        }
    }

    private void OnSearchPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !string.IsNullOrEmpty(TxtSearchReports.Text))
        {
            TxtSearchReports.Clear();
            TxtSearchReports.CaretIndex = 0;
            TxtSearchReports.SelectionLength = 0;
            e.Handled = true;
        }
    }

    private void OnClearSearchClicked(object sender, RoutedEventArgs e)
    {
        TxtSearchReports.Clear();
        TxtSearchReports.Focus();
        TxtSearchReports.CaretIndex = 0;
        TxtSearchReports.SelectionLength = 0;
        UpdateSearchPlaceholderState();
    }

    private void OnEmptyNewReportClicked(object sender, RoutedEventArgs e)
    {
        if (_vm.Count > 0) OnClearSearchClicked(sender, e);
        else NewReportRequested?.Invoke();
    }

    /// <summary>"No reports yet" would be wrong, and alarming, when reports exist and only the search finds nothing.</summary>
    private void UpdateEmptyState()
    {
        if (_loc is null) return;
        bool searchOnly = _vm.Count > 0;
        TxtArchiveEmptyTitle.Text = _loc.Get(searchOnly ? "center.noMatchTitle" : "center.emptyTitle");
        TxtArchiveEmptyDesc.Text = _loc.Get(searchOnly ? "center.noMatchDesc" : "center.emptyDesc");
        BtnEmptyNewReport.Content = _loc.Get(searchOnly ? "center.clearSearch" : "result.newReport");
    }

    private void OnCenterMore(object sender, RoutedEventArgs e)
    {
        MenuReport.PlacementTarget = BtnCenterMore;
        MenuReport.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        MenuReport.VerticalOffset = 4;
        MenuReport.IsOpen = true;
    }

    private void OnReportDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.OriginalSource is not DependencyObject source || IsInsideCheckBox(source)) return;
        e.Handled = true;
        OnCenterOpen(sender, e);
    }

    private static bool IsInsideCheckBox(DependencyObject source)
    {
        for (DependencyObject? d = source; d is not null and not ListBoxItem; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (d is CheckBox) return true;
        }

        return false;
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (_selectedArchiveEntry is null || Keyboard.Modifiers != ModifierKeys.None || _isBulkDeleting) return;
        switch (e.Key)
        {
            case Key.Enter when BtnCenterOpen.IsEnabled:
                OnCenterOpen(sender, e);
                break;
            case Key.F2:
                OnCenterRename(sender, e);
                break;
            case Key.Delete:
                OnCenterDelete(sender, e);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    public async Task ActivateAndLoadAsync(string? selectReportId = null)
    {
        _isActive = true;
        RefreshArchiveList(selectReportId);
        await EnsureWebViewInitializedAsync();
        await LoadSelectedPreviewAsync();
    }

    public async Task SwitchToHtmlPreviewAsync()
    {
        _previewPreferPdf = false;
        UpdatePreviewModeButtons();
        await LoadSelectedPreviewAsync();
    }

    public void RefreshThemeVisuals()
    {
        RenderArchiveListFiltered();
        UpdatePreviewModeButtons();
    }

    public void ApplyLocalization()
    {
        if (_loc is null) return;

        TxtCenterTitle.Text = _loc.Get("center.title");
        TxtCenterSubtitle.Text = _loc.Get("center.subtitle");
        TxtSearchPlaceholder.Text = _loc.Get("center.searchPlaceholder");
        TxtSearchReports.ToolTip = _loc.Get("center.searchPlaceholder");
        BtnRefreshArchive.Content = _loc.Get("center.refresh");
        AutomationProperties.SetName(TxtSearchReports, _loc.Get("center.searchPlaceholder"));
        BtnClearSearch.ToolTip = _loc.Get("center.clearSearch");
        AutomationProperties.SetName(BtnClearSearch, _loc.Get("center.clearSearch"));
        AutomationProperties.SetName(ListArchiveReports, _loc.Get("center.title"));
        AutomationProperties.SetName(BtnZoomIn, _loc.Get("center.zoomIn"));
        AutomationProperties.SetName(BtnZoomOut, _loc.Get("center.zoomOut"));
        UpdateSearchPlaceholderState();
        BtnPreviewPdf.Content = _loc.Get("center.preview.pdf");
        BtnPreviewHtml.Content = _loc.Get("center.preview.html");
        TxtPreviewLoading.Text = _loc.Get("center.preview.loading");
        BtnZoomIn.ToolTip = _loc.Get("center.zoomIn");
        BtnZoomOut.ToolTip = _loc.Get("center.zoomOut");
        BtnZoomReset.Content = $"{(int)Math.Round(_zoomFactor * 100)}%";
        BtnCenterCompare.Content = _loc.Get("center.action.compare");
        BtnCenterCompare.ToolTip = _loc.Get("center.compareHint");
        BtnCenterOpen.Content = _loc.Get("result.openReport");
        TxtCenterMore.Text = _loc.Get("center.action.more");
        AutomationProperties.SetName(BtnCenterMore, _loc.Get("center.action.more"));
        MnuOpenPdf.Header = _loc.Get("center.action.openPdf");
        MnuOpenHtml.Header = _loc.Get("center.action.openHtml");
        MnuOpenFolder.Header = _loc.Get("center.action.openFolder");
        MnuRename.Header = _loc.Get("center.action.rename");
        MnuExport.Header = _loc.Get("center.action.export");
        MnuDelete.Header = _loc.Get("center.action.delete");
        BtnCenterHandover.Content = _loc.Get("center.action.handover");
        BtnBulkInventory.Content = _loc.Get("center.bulk.exportInventory");
        BtnBulkInventory.ToolTip = _loc.Get("center.bulk.exportInventoryTip");
        ChkSelectAll.Content = _loc.Get("center.bulk.selectAll");
        BtnBulkDelete.Content = _loc.Get("center.bulk.deleteSelected");
        BtnBulkCompare.Content = _loc.Get("center.bulk.compareSelected");
        BtnBulkCompare.ToolTip = _loc.Get("center.bulk.compareSelectedTip");
        if (_selectedArchiveEntry is null)
        {
            TxtPreviewStatus.Text = _loc.Get("center.preview.placeholder");
        }

        UpdatePreviewModeButtons();
        RenderArchiveListFiltered();
    }

    public void RefreshArchiveList(string? selectReportId = null)
    {
        _handoverBlockCache.Clear();
        _vm.Reload(_outputDirectory);
        ArchiveCountChanged?.Invoke(_vm.Count);
        RenderArchiveListFiltered(selectReportId);
    }

    public void RenderArchiveListFiltered(string? selectReportId = null)
    {
        if (_loc is null) return;
        string? keepSelectedId = selectReportId ?? _selectedArchiveEntry?.Id;

        // Prune checked IDs that no longer exist in the archive
        var validIds = new HashSet<string>(_vm.AllEntries.Select(e => e.Id), StringComparer.OrdinalIgnoreCase);
        _checkedReportIds.IntersectWith(validIds);

        List<ArchiveListItemViewModel> filtered = _vm.BuildFilteredItems(TxtSearchReports.Text, _loc, this, _checkedReportIds);
        _currentItems = filtered;
        ListArchiveReports.ItemsSource = filtered;
        PanelArchiveEmpty.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateEmptyState();
        BulkToolbar.Visibility = filtered.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateBulkSelectionState();

        if (!string.IsNullOrWhiteSpace(keepSelectedId))
        {
            ArchiveListItemViewModel? match = filtered.FirstOrDefault(x => x.Entry.Id == keepSelectedId);
            if (match is not null)
            {
                ListArchiveReports.SelectedItem = match;
                return;
            }
        }

        if (filtered.Count > 0 && ListArchiveReports.SelectedItem is null)
        {
            ListArchiveReports.SelectedIndex = 0;
        }
        else if (filtered.Count == 0)
        {
            _selectedArchiveEntry = null;
            UpdateCenterActionButtons();
            ShowPreviewFallback(_loc.Get("center.preview.placeholder"));
        }
    }

    // Checked/Unchecked (not Click) so mouse, keyboard (Space) and UI Automation toggles all update the bulk bar
    private void OnItemCheckBoxChanged(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is CheckBox { DataContext: ArchiveListItemViewModel item } chk)
        {
            // Read the control state directly: the Checked event can fire before the TwoWay binding writes back
            bool isChecked = chk.IsChecked == true;
            item.IsChecked = isChecked;
            if (isChecked)
            {
                _checkedReportIds.Add(item.Entry.Id);
            }
            else
            {
                _checkedReportIds.Remove(item.Entry.Id);
            }
            UpdateBulkSelectionState();
        }
    }

    private void OnSelectAllClicked(object sender, RoutedEventArgs e)
    {
        if (_currentItems.Count == 0) return;

        // If all visible items are already checked, clear all; otherwise check all visible items
        bool allVisibleChecked = _currentItems.All(i => i.IsChecked);
        bool targetState = !allVisibleChecked;

        foreach (ArchiveListItemViewModel item in _currentItems)
        {
            item.IsChecked = targetState;
            if (targetState)
            {
                _checkedReportIds.Add(item.Entry.Id);
            }
            else
            {
                _checkedReportIds.Remove(item.Entry.Id);
            }
        }

        UpdateBulkSelectionState();
    }

    private void UpdateBulkSelectionState()
    {
        if (_loc is null) return;

        int visibleTotal = _currentItems.Count;
        int visibleChecked = _currentItems.Count(i => i.IsChecked);

        if (visibleTotal == 0 || visibleChecked == 0)
        {
            ChkSelectAll.IsChecked = false;
            ChkSelectAll.Content = _loc.Get("center.bulk.selectAll");
        }
        else if (visibleChecked == visibleTotal)
        {
            ChkSelectAll.IsChecked = true;
            ChkSelectAll.Content = _loc.Get("center.bulk.clearSelection");
        }
        else
        {
            ChkSelectAll.IsChecked = null;
            ChkSelectAll.Content = _loc.Get("center.bulk.selectAll");
        }

        BadgeSelectedCount.Visibility = visibleChecked > 0 ? Visibility.Visible : Visibility.Collapsed;
        PanelBulkActions.Visibility = BadgeSelectedCount.Visibility;
        TxtSelectedCount.Text = _loc.Format("center.bulk.selectedCount", visibleChecked);
        BtnBulkDelete.IsEnabled = visibleChecked > 0 && !_isBulkDeleting;
        BtnBulkInventory.IsEnabled = visibleChecked > 0 && !_isBulkDeleting;

        // Enable direct checkbox-driven 2-report comparison when exactly 2 checked items have valid JSON snapshots
        List<ReportArchiveEntry> checkedEntries = _currentItems
            .Where(i => i.IsChecked)
            .Select(i => i.Entry)
            .ToList();
        bool canCompareChecked = checkedEntries.Count == 2 &&
                                 checkedEntries.All(e => !string.IsNullOrWhiteSpace(e.JsonPath) && File.Exists(e.JsonPath));
        BtnBulkCompare.Visibility = checkedEntries.Count == 2 ? Visibility.Visible : Visibility.Collapsed;
        BtnBulkCompare.IsEnabled = canCompareChecked && !_isBulkDeleting;
    }

    private void OnBulkCompare(object sender, RoutedEventArgs e)
    {
        if (_loc is null) return;
        List<ReportArchiveEntry> checkedJson = _currentItems
            .Where(i => i.IsChecked)
            .Select(i => i.Entry)
            .Where(entry => !string.IsNullOrWhiteSpace(entry.JsonPath) && File.Exists(entry.JsonPath))
            .ToList();

        if (checkedJson.Count != 2)
        {
            AppDialog.Inform(this, _loc, _loc.Get("diff.title"), _loc.Get("center.compareNoJson"));
            return;
        }

        var win = new ReportDiffWindow(_loc, checkedJson[0], _vm.AllEntries, checkedJson[1])
        {
            Owner = Window.GetWindow(this)
        };
        win.ShowDialog();
    }

    private async void OnBulkDelete(object sender, RoutedEventArgs e)
    {
        if (_loc is null || _isBulkDeleting) return;

        // Restrict bulk deletion strictly to currently visible checked items so filtered-out reports are never deleted unexpectedly
        List<ReportArchiveEntry> targets = _currentItems
            .Where(i => i.IsChecked)
            .Select(i => i.Entry)
            .ToList();

        if (targets.Count == 0)
        {
            UpdateBulkSelectionState();
            return;
        }

        bool deletingAll = targets.Count == _vm.Count && _vm.Count > 1;
        string sampleList = string.Join("\n• ", targets.Take(5).Select(t => t.DisplayName));
        if (targets.Count > 5)
        {
            sampleList += $"\n• (+{targets.Count - 5} ...)";
        }

        string msg = deletingAll
            ? _loc.Format("center.bulk.deleteAllConfirmMsg", targets.Count, sampleList)
            : _loc.Format("center.bulk.deleteConfirmMsg", targets.Count, sampleList);

        if (!AppDialog.Confirm(this, _loc, _loc.Get("center.bulk.deleteConfirmTitle"), msg, _loc.Format("center.bulk.deleteConfirmAction", targets.Count), DialogKind.Danger)) return;

        _isBulkDeleting = true;
        BtnBulkDelete.IsEnabled = false;
        ListArchiveReports.IsEnabled = false;
        ReleasePreviewFileLock();
        await Task.Delay(120);

        try
        {
            (int deletedCount, int notFoundCount, int inUseCount) = _vm.DeleteBatch(_outputDirectory, targets.Select(t => t.Id));
            foreach (ReportArchiveEntry t in targets) _checkedReportIds.Remove(t.Id);
            _selectedArchiveEntry = null;
            RefreshArchiveList();
            await LoadSelectedPreviewAsync();
            if (deletedCount > 0)
            {
                var stillListed = _vm.AllEntries.Select(entry => entry.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
                ReportsDeleted?.Invoke(targets.Select(t => t.Id).Where(id => !stillListed.Contains(id)).ToList());
            }

            if (inUseCount > 0)
            {
                AppDialog.Inform(this, _loc, _loc.Get("center.bulk.deleteConfirmTitle"), _loc.Format("center.bulk.deleteInUse", deletedCount, inUseCount), DialogKind.Warning);
            }
            else if (deletedCount == 0)
            {
                AppDialog.Inform(this, _loc, _loc.Get("center.bulk.deleteConfirmTitle"), _loc.Get("center.bulk.deleteNoneFound"));
            }
            else if (notFoundCount > 0)
            {
                AppDialog.Inform(this, _loc, _loc.Get("center.bulk.deleteConfirmTitle"), _loc.Format("center.bulk.deletePartial", deletedCount, notFoundCount));
            }
        }
        catch (Exception ex)
        {
            App.Logger.Error("ReportCenter", "Failed to bulk delete archived reports.", ex);
            AppDialog.Inform(this, _loc, _loc.Get("center.bulk.deleteConfirmTitle"), _loc.Get("center.bulk.deleteFailed"), DialogKind.Warning);
        }
        finally
        {
            _isBulkDeleting = false;
            ListArchiveReports.IsEnabled = true;
            UpdateBulkSelectionState();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { PreviewWebView.Dispose(); } catch { /* ignore */ }
        GC.SuppressFinalize(this);
    }

    private void OnViewSizeChanged(object sender, SizeChangedEventArgs e)
    {
        double w = e.NewSize.Width;

        // 1. Header search row adapts cleanly below title on narrow screens
        if (w < 780)
        {
            ColHeaderSearch.Width = new GridLength(0);
            Grid.SetRow(PanelHeaderSearch, 1);
            Grid.SetColumn(PanelHeaderSearch, 0);
            PanelHeaderSearch.Margin = new Thickness(0, 10, 0, 0);
            SearchHost.MaxWidth = double.PositiveInfinity;
        }
        else
        {
            ColHeaderSearch.Width = GridLength.Auto;
            Grid.SetRow(PanelHeaderSearch, 0);
            Grid.SetColumn(PanelHeaderSearch, 1);
            PanelHeaderSearch.Margin = new Thickness(0);
            SearchHost.MaxWidth = 320;
        }

        // 2. Master-Detail switches from Side-by-Side (>= 880px) to Clean Stacked Split (< 880px)
        if (w < 880)
        {
            ColLeftList.MinWidth = 0;
            ColLeftList.Width = new GridLength(1, GridUnitType.Star);
            ColSplitter.Width = new GridLength(0);
            ColRightPreview.Width = new GridLength(0);
            VerticalSplitter.Visibility = Visibility.Collapsed;

            RowSplitTop.Height = new GridLength(225, GridUnitType.Pixel);
            RowSplitGap.Height = new GridLength(10, GridUnitType.Pixel);
            RowSplitBottom.Height = new GridLength(1, GridUnitType.Star);

            Grid.SetRow(PanelLeftList, 0);
            Grid.SetColumn(PanelLeftList, 0);
            Grid.SetRow(PanelRightPreview, 2);
            Grid.SetColumn(PanelRightPreview, 0);
        }
        else
        {
            ColLeftList.MinWidth = 250;
            ColLeftList.Width = new GridLength(Math.Min(360, Math.Max(280, w * 0.30)), GridUnitType.Pixel);
            ColSplitter.Width = new GridLength(10, GridUnitType.Pixel);
            ColRightPreview.Width = new GridLength(1, GridUnitType.Star);
            VerticalSplitter.Visibility = Visibility.Visible;

            RowSplitTop.Height = new GridLength(1, GridUnitType.Star);
            RowSplitGap.Height = new GridLength(0);
            RowSplitBottom.Height = new GridLength(0);

            Grid.SetRow(PanelLeftList, 0);
            Grid.SetColumn(PanelLeftList, 0);
            Grid.SetRow(PanelRightPreview, 0);
            Grid.SetColumn(PanelRightPreview, 2);
        }
    }

    private void OnSearchReportsChanged(object sender, TextChangedEventArgs e)
    {
        UpdateSearchPlaceholderState();
        RenderArchiveListFiltered();
    }

    private async void OnRefreshArchive(object sender, RoutedEventArgs e)
    {
        RefreshArchiveList();
        await LoadSelectedPreviewAsync();
    }

    private async void OnArchiveSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ListArchiveReports.SelectedItem is ArchiveListItemViewModel item)
        {
            _selectedArchiveEntry = item.Entry;
            TxtSelectedReportName.Text = item.Entry.DisplayName;
            TxtSelectedReportName.ToolTip = item.Entry.DisplayName;
            TxtSelectedReportMeta.Text = $"{item.DeviceAndTypeText} · {item.DateText} · {item.FormatsText}";
            TxtSelectedReportMeta.ToolTip = item.LocationTooltip;
        }
        else
        {
            _selectedArchiveEntry = null;
            TxtSelectedReportName.Text = string.Empty;
            TxtSelectedReportName.ToolTip = null;
            TxtSelectedReportMeta.Text = string.Empty;
            TxtSelectedReportMeta.ToolTip = null;
        }

        UpdateCenterActionButtons();
        if (_isActive)
        {
            await LoadSelectedPreviewAsync();
        }
    }

    private void UpdateCenterActionButtons()
    {
        ReportArchiveEntry? entry = _selectedArchiveEntry;
        bool hasEntry = entry is not null;
        bool hasPdf = hasEntry && !string.IsNullOrWhiteSpace(entry!.PdfPath) && File.Exists(entry.PdfPath);
        bool hasHtml = hasEntry && !string.IsNullOrWhiteSpace(entry!.HtmlPath) && File.Exists(entry.HtmlPath);
        bool hasJson = hasEntry && !string.IsNullOrWhiteSpace(entry!.JsonPath) && File.Exists(entry.JsonPath);

        BtnCenterCompare.IsEnabled = hasJson && _vm.JsonCapableCount >= 2;
        BtnCenterOpen.IsEnabled = hasPdf || hasHtml;
        BtnCenterMore.IsEnabled = hasEntry;
        MnuOpenPdf.IsEnabled = hasPdf;
        MnuOpenHtml.IsEnabled = hasHtml;
        MnuOpenFolder.IsEnabled = hasEntry;
        MnuRename.IsEnabled = hasEntry;
        MnuExport.IsEnabled = hasEntry && (hasPdf || hasHtml || hasJson || (!string.IsNullOrWhiteSpace(entry!.DocxPath) && File.Exists(entry.DocxPath)));
        MnuDelete.IsEnabled = hasEntry;
        UpdateHandoverButton(entry, hasJson);

        BtnPreviewPdf.IsEnabled = hasPdf;
        BtnPreviewHtml.IsEnabled = hasHtml;
        UpdatePreviewModeButtons();
    }

    private void UpdatePreviewModeButtons()
    {
        Brush activeBg = (TryFindResource("PrimaryButtonBrush") as Brush) ?? Brushes.RoyalBlue;
        Brush normalBg = (TryFindResource("SecondaryBtnBgBrush") as Brush) ?? Brushes.White;
        Brush normalFg = (TryFindResource("SecondaryBtnFgBrush") as Brush) ?? Brushes.Black;

        bool pdfActive = _previewPreferPdf && BtnPreviewPdf.IsEnabled;
        bool htmlActive = !pdfActive && BtnPreviewHtml.IsEnabled;

        BtnPreviewPdf.Background = pdfActive ? activeBg : normalBg;
        BtnPreviewPdf.Foreground = pdfActive ? Brushes.White : normalFg;

        BtnPreviewHtml.Background = htmlActive ? activeBg : normalBg;
        BtnPreviewHtml.Foreground = htmlActive ? Brushes.White : normalFg;
    }

    private Task EnsureWebViewInitializedAsync()
    {
        if (_webViewInitialized || _webViewFailed) return Task.CompletedTask;
        _webViewInitTask ??= InitializeWebViewCoreAsync();
        return _webViewInitTask;
    }

    private async Task InitializeWebViewCoreAsync()
    {
        try
        {
            TxtPreviewLoading.Visibility = Visibility.Visible;
            PreviewWebView.Visibility = Visibility.Visible;

            // Isolate WebView2 user-data directory by elevation level to avoid 0x8007139F
            // (ERROR_INVALID_STATE) when switching between Standard and Administrator sessions.
            string profileSubdir = ElevationHelper.IsAdministrator() ? "WebView2-Admin" : "WebView2-User";
            string userDataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ITDeviceReporting",
                profileSubdir);
            Directory.CreateDirectory(userDataDir);

            CoreWebView2Environment env;
            try
            {
                env = await CoreWebView2Environment.CreateAsync(null, userDataDir);
                await PreviewWebView.EnsureCoreWebView2Async(env);
            }
            catch (Exception primaryEx)
            {
                App.Logger.Warning("ReportCenter", $"Primary WebView2 profile failed ({primaryEx.GetType().Name}); retrying with isolated session folder.");
                string fallbackDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ITDeviceReporting",
                    "WebView2-Session",
                    $"p-{Environment.ProcessId}");
                Directory.CreateDirectory(fallbackDir);
                env = await CoreWebView2Environment.CreateAsync(null, fallbackDir);
                await PreviewWebView.EnsureCoreWebView2Async(env);
            }
            if (!_disposed && PreviewWebView.CoreWebView2 is not null)
            {
                CoreWebView2 core = PreviewWebView.CoreWebView2;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreBrowserAcceleratorKeysEnabled = false;
                core.Settings.IsWebMessageEnabled = false;
                core.Settings.AreHostObjectsAllowed = false;
                core.Settings.IsGeneralAutofillEnabled = false;
                core.Settings.IsPasswordAutosaveEnabled = false;

                // Hardened preview guard: allow ONLY about:blank and exact validated local report file URI (or #fragment on it)
                bool IsAllowedPreviewUri(string uri)
                {
                    if (string.IsNullOrWhiteSpace(uri)) return false;
                    if (uri.Equals("about:blank", StringComparison.OrdinalIgnoreCase)) return true;
                    if (string.IsNullOrWhiteSpace(_allowedPreviewUri)) return false;
                    if (uri.Equals(_allowedPreviewUri, StringComparison.OrdinalIgnoreCase)) return true;
                    return uri.StartsWith(_allowedPreviewUri + "#", StringComparison.OrdinalIgnoreCase);
                }

                core.NavigationStarting += (_, navArgs) =>
                {
                    if (!IsAllowedPreviewUri(navArgs.Uri ?? string.Empty))
                    {
                        navArgs.Cancel = true;
                    }
                };
                core.FrameNavigationStarting += (_, frameArgs) => frameArgs.Cancel = true;
                core.NewWindowRequested += (_, winArgs) => winArgs.Handled = true;
                core.DownloadStarting += (_, dlArgs) => dlArgs.Cancel = true;
                core.PermissionRequested += (_, permArgs) => permArgs.State = CoreWebView2PermissionState.Deny;

                // Block all outbound network / external subresource requests (fetch, img, iframe, UNC file://) inside local preview
                core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
                core.WebResourceRequested += (_, reqArgs) =>
                {
                    string reqUri = reqArgs.Request.Uri ?? string.Empty;
                    bool safeInlineData = reqUri.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase);
                    bool safeBrowserInternal = reqUri.StartsWith("edge://", StringComparison.OrdinalIgnoreCase) ||
                                               reqUri.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase);
                    if (!IsAllowedPreviewUri(reqUri) && !safeInlineData && !safeBrowserInternal)
                    {
                        reqArgs.Response = core.Environment.CreateWebResourceResponse(null, 403, "Blocked", string.Empty);
                    }
                };

                core.NavigationCompleted += (_, _) =>
                {
                    if (_disposed) return;
                    Dispatcher.BeginInvoke(() =>
                    {
                        if (!_disposed) TxtPreviewLoading.Visibility = Visibility.Collapsed;
                    });
                };
            }

            _webViewInitialized = !_disposed;
        }
        catch (Exception ex)
        {
            _webViewFailed = true;
            TxtPreviewLoading.Visibility = Visibility.Collapsed;
            App.Logger.Warning("ReportCenter", $"WebView2 initialization failed: {ex.GetType().Name}: {ex.Message}");
            if (_loc is not null) ShowPreviewFallback(_loc.Get("center.preview.unavailable"));
        }
    }

    private async Task LoadSelectedPreviewAsync()
    {
        if (_disposed || _loc is null) return;
        int seq = ++_previewLoadSeq;

        if (_selectedArchiveEntry is null)
        {
            ShowPreviewFallback(_loc.Get("center.preview.placeholder"));
            return;
        }

        string? pdfPath = _selectedArchiveEntry.PdfPath;
        string? htmlPath = _selectedArchiveEntry.HtmlPath;

        bool pdfExists = PathSecurity.IsAllowedReportFilePath(_outputDirectory, pdfPath, ".pdf") &&
                         PdfReportGenerator.IsValidPdfFile(pdfPath!);
        bool htmlExists = PathSecurity.IsAllowedReportFilePath(_outputDirectory, htmlPath, ".html");

        string? targetPath = _previewPreferPdf
            ? (pdfExists ? pdfPath : (htmlExists ? htmlPath : null))
            : (htmlExists ? htmlPath : (pdfExists ? pdfPath : null));

        if (string.IsNullOrWhiteSpace(targetPath))
        {
            ShowPreviewFallback(_loc.Get("center.preview.missing"));
            return;
        }

        TxtPreviewLoading.Visibility = Visibility.Visible;
        await EnsureWebViewInitializedAsync();
        if (_disposed || !_isActive || seq != _previewLoadSeq) return;
        if (_webViewFailed || !_webViewInitialized || PreviewWebView.CoreWebView2 is null)
        {
            TxtPreviewLoading.Visibility = Visibility.Collapsed;
            ShowPreviewFallback(_loc.Get("center.preview.unavailable"));
            return;
        }

        try
        {
            PanelPreviewFallback.Visibility = Visibility.Collapsed;
            PreviewWebView.Visibility = Visibility.Visible;
            PreviewWebView.ZoomFactor = _zoomFactor;
            _allowedPreviewUri = new Uri(Path.GetFullPath(targetPath)).AbsoluteUri;
            PreviewWebView.CoreWebView2.Navigate(_allowedPreviewUri);
            UpdatePreviewModeButtons();
        }
        catch (Exception ex)
        {
            TxtPreviewLoading.Visibility = Visibility.Collapsed;
            App.Logger.Warning("ReportCenter", $"Preview navigation failed: {ex.GetType().Name}");
            ShowPreviewFallback(_loc.Get("center.preview.unavailable"));
        }
    }

    private void ReleasePreviewFileLock()
    {
        try
        {
            _allowedPreviewUri = null;
            if (_webViewInitialized && PreviewWebView.CoreWebView2 is not null)
            {
                PreviewWebView.CoreWebView2.Navigate("about:blank");
            }
        }
        catch
        {
            // Best effort
        }
    }

    private void ShowPreviewFallback(string message)
    {
        ReleasePreviewFileLock();
        TxtPreviewLoading.Visibility = Visibility.Collapsed;
        PreviewWebView.Visibility = Visibility.Collapsed;
        PanelPreviewFallback.Visibility = Visibility.Visible;
        TxtPreviewStatus.Text = message;
    }

    private async void OnPreviewPdfMode(object sender, RoutedEventArgs e)
    {
        _previewPreferPdf = true;
        UpdatePreviewModeButtons();
        await LoadSelectedPreviewAsync();
    }

    private async void OnPreviewHtmlMode(object sender, RoutedEventArgs e)
    {
        _previewPreferPdf = false;
        UpdatePreviewModeButtons();
        await LoadSelectedPreviewAsync();
    }

    private void OnZoomIn(object sender, RoutedEventArgs e) => SetPreviewZoom(Math.Min(2.0, _zoomFactor + 0.15));
    private void OnZoomOut(object sender, RoutedEventArgs e) => SetPreviewZoom(Math.Max(0.5, _zoomFactor - 0.15));
    private void OnZoomReset(object sender, RoutedEventArgs e) => SetPreviewZoom(1.0);

    private void SetPreviewZoom(double factor)
    {
        _zoomFactor = Math.Round(factor, 2);
        BtnZoomReset.Content = $"{(int)Math.Round(_zoomFactor * 100)}%";
        if (_webViewInitialized)
        {
            try { PreviewWebView.ZoomFactor = _zoomFactor; } catch { /* ignore */ }
        }
    }

    private void OnCenterCompare(object sender, RoutedEventArgs e)
    {
        if (_loc is null) return;

        // If the user checked exactly 2 JSON-capable reports via checkboxes, compare those exact two directly!
        List<ReportArchiveEntry> checkedJson = _currentItems
            .Where(i => i.IsChecked)
            .Select(i => i.Entry)
            .Where(entry => !string.IsNullOrWhiteSpace(entry.JsonPath) && File.Exists(entry.JsonPath))
            .ToList();

        ReportDiffWindow win;
        if (checkedJson.Count == 2)
        {
            win = new ReportDiffWindow(_loc, checkedJson[0], _vm.AllEntries, checkedJson[1])
            {
                Owner = Window.GetWindow(this)
            };
        }
        else
        {
            if (_selectedArchiveEntry is null) return;
            win = new ReportDiffWindow(_loc, _selectedArchiveEntry, _vm.AllEntries)
            {
                Owner = Window.GetWindow(this)
            };
        }

        win.ShowDialog();
    }

    private void OnCenterOpen(object sender, RoutedEventArgs e)
    {
        if (File.Exists(_selectedArchiveEntry?.PdfPath)) OnCenterOpenPdf(sender, e);
        else OnCenterOpenHtml(sender, e);
    }

    private void OnCenterOpenPdf(object sender, RoutedEventArgs e)
    {
        if (!TryOpenFileWithWarn(_selectedArchiveEntry?.PdfPath, ".pdf")) RefreshArchiveList();
    }

    private void OnCenterOpenHtml(object sender, RoutedEventArgs e)
    {
        if (!TryOpenFileWithWarn(_selectedArchiveEntry?.HtmlPath, ".html")) RefreshArchiveList();
    }

    private void OnCenterOpenFolder(object sender, RoutedEventArgs e)
    {
        if (_selectedArchiveEntry is null) return;
        string? fileToSelect = PathSecurity.IsAllowedReportFilePath(_outputDirectory, _selectedArchiveEntry.PdfPath, ".pdf")
            ? _selectedArchiveEntry.PdfPath
            : PathSecurity.IsAllowedReportFilePath(_outputDirectory, _selectedArchiveEntry.HtmlPath, ".html")
                ? _selectedArchiveEntry.HtmlPath
                : null;

        if (!string.IsNullOrWhiteSpace(fileToSelect))
        {
            if (ShellLauncher.ShowInFolder(fileToSelect)) return;
        }

        if (Directory.Exists(_outputDirectory) && !PathSecurity.HasReparsePointInChain(_outputDirectory))
        {
            ShellLauncher.Open(_outputDirectory);
        }
    }

    private async void OnCenterRename(object sender, RoutedEventArgs e)
    {
        if (_selectedArchiveEntry is null || _loc is null) return;
        string idToRename = _selectedArchiveEntry.Id;
        var dlg = new RenameReportDialog(_loc, _selectedArchiveEntry.DisplayName)
        {
            Owner = Window.GetWindow(this)
        };
        if (dlg.ShowDialog() != true || string.IsNullOrWhiteSpace(dlg.NewDisplayName)) return;

        string newName = dlg.NewDisplayName;
        ReleasePreviewFileLock();
        await Task.Delay(120);

        try
        {
            ReportArchiveEntry? updated = _vm.Rename(_outputDirectory, idToRename, newName);
            if (updated is null)
            {
                AppDialog.Inform(this, _loc, _loc.Get("center.renameTitle"), _loc.Get("settings.invalidPath"), DialogKind.Warning);
                await LoadSelectedPreviewAsync();
                return;
            }

            RefreshArchiveList(updated.Id);
            await LoadSelectedPreviewAsync();
        }
        catch (Exception ex)
        {
            App.Logger.Error("ReportCenter", "Failed to rename archived report.", ex);
            AppDialog.Inform(this, _loc, _loc.Get("center.renameTitle"), _loc.Get("error.unexpectedMessage"), DialogKind.Warning);
        }
    }

    private void OnCenterExport(object sender, RoutedEventArgs e)
    {
        if (_selectedArchiveEntry is null || _loc is null) return;
        var dlg = new OpenFolderDialog
        {
            Title = _loc.Get("center.action.export"),
            InitialDirectory = ElevationHelper.ResolveDefaultDesktopDirectory()
        };

        if (dlg.ShowDialog(Window.GetWindow(this)) != true || string.IsNullOrWhiteSpace(dlg.FolderName)) return;

        try
        {
            int copied = _vm.Export(_selectedArchiveEntry, dlg.FolderName);
            if (copied > 0)
            {
                AppDialog.Inform(this, _loc, _loc.Get("center.action.export"), _loc.Format("center.exportSuccess", copied), DialogKind.Success);
            }
            else
            {
                AppDialog.Inform(this, _loc, _loc.Get("center.action.export"), _loc.Get("center.missingFileWarn"), DialogKind.Warning);
                RefreshArchiveList();
            }
        }
        catch (Exception ex)
        {
            App.Logger.Error("ReportCenter", "Failed to export archived report.", ex);
            AppDialog.Inform(this, _loc, _loc.Get("center.action.export"), _loc.Get("error.outputNotWritable"), DialogKind.Warning);
        }
    }

    private async void OnCenterDelete(object sender, RoutedEventArgs e)
    {
        if (_selectedArchiveEntry is null || _loc is null) return;
        if (!AppDialog.Confirm(
                this,
                _loc,
                _loc.Get("center.deleteConfirmTitle"),
                _loc.Format("center.deleteConfirmMsg", _selectedArchiveEntry.DisplayName),
                _loc.Get("center.deleteConfirmAction"),
                DialogKind.Danger))
        {
            return;
        }

        string idToDelete = _selectedArchiveEntry.Id;
        ReleasePreviewFileLock();
        await Task.Delay(120);

        try
        {
            if (!_vm.Delete(_outputDirectory, idToDelete))
            {
                RefreshArchiveList(idToDelete);
                await LoadSelectedPreviewAsync();
                AppDialog.Inform(this, _loc, _loc.Get("center.deleteConfirmTitle"), _loc.Get("center.deleteInUse"), DialogKind.Warning);
                return;
            }

            _checkedReportIds.Remove(idToDelete);
            _selectedArchiveEntry = null;
            RefreshArchiveList();
            await LoadSelectedPreviewAsync();
            ReportsDeleted?.Invoke([idToDelete]);
        }
        catch (Exception ex)
        {
            App.Logger.Error("ReportCenter", "Failed to delete archived report.", ex);
            AppDialog.Inform(this, _loc, _loc.Get("center.deleteConfirmTitle"), _loc.Get("error.unexpectedMessage"), DialogKind.Warning);
        }
    }

    private FullDeviceReport? LoadEntryReport(ReportArchiveEntry entry)
    {
        if (!PathSecurity.IsAllowedReportFilePath(_outputDirectory, entry.JsonPath, ".json")) return null;
        try
        {
            return ReportDiffService.TryLoadJsonReport(entry.JsonPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            App.Logger.Error("ReportCenter", "Could not read report JSON.", ex);
            return null;
        }
    }

    private void UpdateHandoverButton(ReportArchiveEntry? entry, bool hasJson)
    {
        if (_loc is null) return;
        if (entry is null)
        {
            BtnCenterHandover.IsEnabled = false;
            BtnCenterHandover.ToolTip = _loc.Get("center.action.handoverTip");
            return;
        }

        if (!_handoverBlockCache.TryGetValue(entry.Id, out string? reason))
        {
            FullDeviceReport? report = hasJson ? LoadEntryReport(entry) : null;
            reason = HandoverFormRules.BlockReason(report, hasJson && report is not null);
            _handoverBlockCache[entry.Id] = reason;
        }

        BtnCenterHandover.IsEnabled = reason is null;
        BtnCenterHandover.ToolTip = reason is null ? _loc.Get("center.action.handoverTip") : _loc.Get(reason);
    }

    private void OnCenterHandover(object sender, RoutedEventArgs e)
    {
        if (_selectedArchiveEntry is null || _loc is null) return;
        FullDeviceReport? report = LoadEntryReport(_selectedArchiveEntry);
        string? reason = HandoverFormRules.BlockReason(report, report is not null);
        if (reason is not null || report is null)
        {
            AppDialog.Inform(this, _loc, _loc.Get("center.action.handover"), _loc.Get(reason ?? HandoverFormRules.MissingJsonKey));
            return;
        }

        var window = new HandoverFormWindow(_loc, _prefs ?? UserPreferences.Load(), report, _outputDirectory)
        {
            Owner = Window.GetWindow(this),
        };
        window.ShowDialog();
    }

    private void OnBulkInventoryExport(object sender, RoutedEventArgs e)
    {
        if (_loc is null) return;
        List<ReportArchiveEntry> selected = _currentItems.Where(i => i.IsChecked).Select(i => i.Entry).ToList();
        if (selected.Count == 0) return;

        var dialog = new InventoryExportDialog(_loc, selected.Count) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true) return;

        string? lastFolder = _prefs?.LastInventoryExportFolder;
        var folderDialog = new OpenFolderDialog
        {
            Title = _loc.Get("inventory.ui.title"),
            InitialDirectory = !string.IsNullOrWhiteSpace(lastFolder) && Directory.Exists(lastFolder)
                ? lastFolder
                : ElevationHelper.ResolveDefaultDesktopDirectory(),
        };
        if (folderDialog.ShowDialog(Window.GetWindow(this)) != true || string.IsNullOrWhiteSpace(folderDialog.FolderName)) return;

        var reports = new List<FullDeviceReport>();
        int unreadable = 0;
        foreach (ReportArchiveEntry entry in selected)
        {
            FullDeviceReport? report = LoadEntryReport(entry);
            if (report is null) unreadable++;
            else reports.Add(report);
        }

        if (reports.Count == 0)
        {
            AppDialog.Inform(this, _loc, _loc.Get("inventory.ui.title"), _loc.Get("inventory.ui.noReports"), DialogKind.Warning);
            return;
        }

        try
        {
            string outputFolder = PathSecurity.ValidateOutputDirectory(folderDialog.FolderName);
            InventoryExportResult result = InventoryExporter.Export(reports, outputFolder, dialog.SelectedFormat);
            if (_prefs is not null)
            {
                _prefs.LastInventoryExportFolder = outputFolder;
                _prefs.Save();
            }

            string files = string.Join(Environment.NewLine,
                new[] { result.SnipeItCsvPath, result.JsonPath }.Where(p => !string.IsNullOrEmpty(p)).Select(Path.GetFileName));
            string message = _loc.Format("inventory.ui.success", result.DeviceCount, files);
            if (unreadable > 0) message = _loc.Format("inventory.ui.skipped", unreadable) + Environment.NewLine + Environment.NewLine + message;
            App.Logger.Info("ReportCenter", $"Inventory export: {result.DeviceCount} devices from {result.ReportsRead} reports.");

            if (AppDialog.Confirm(this, _loc, _loc.Get("inventory.ui.title"), message, _loc.Get("settings.openFolder"), DialogKind.Success))
            {
                ShellLauncher.Open(outputFolder);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            App.Logger.Error("ReportCenter", "Inventory export failed.", ex);
            AppDialog.Inform(this, _loc, _loc.Get("inventory.ui.title"), _loc.Get("inventory.ui.failed"), DialogKind.Warning);
        }
    }

    private bool TryOpenFileWithWarn(string? path, string expectedExtension)
    {
        // Enforce strict archive root containment + allowed extension before ShellExecute (prevents tampered index RCE when elevated)
        if (!PathSecurity.IsAllowedReportFilePath(_outputDirectory, path, expectedExtension))
        {
            if (_loc is not null)
            {
                AppDialog.Inform(this, _loc, _loc.Get("center.title"), _loc.Get("center.missingFileWarn"), DialogKind.Warning);
            }
            return false;
        }

        ShellLauncher.Open(path!);
        return true;
    }
}
