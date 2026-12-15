using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.DataCollection;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace ITDeviceReporting.App.Views;

public partial class ReportCenterView : UserControl, IDisposable
{
    private readonly ReportCenterViewModel _vm = new();
    private readonly HashSet<string> _checkedReportIds = new(StringComparer.OrdinalIgnoreCase);
    private List<ArchiveListItemViewModel> _currentItems = [];
    private ILocalizer? _loc;
    private string _outputDirectory = string.Empty;
    private ReportArchiveEntry? _selectedArchiveEntry;
    private string? _allowedPreviewUri;
    private bool _previewPreferPdf = true;
    private bool _webViewInitialized;
    private bool _webViewFailed;
    private Task? _webViewInitTask;
    private double _zoomFactor = 1.0;
    private bool _isActive;

    public int ArchiveCount => _vm.Count;
    public event Action<int>? ArchiveCountChanged;

    public ReportCenterView()
    {
        InitializeComponent();
    }

    public void Initialize(ILocalizer localizer, string outputDirectory)
    {
        _loc = localizer;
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
        TxtSearchReports.SelectAll();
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
        TxtArchiveEmptyTitle.Text = _loc.Get("center.emptyTitle");
        TxtArchiveEmptyDesc.Text = _loc.Get("center.emptyDesc");
        BtnPreviewPdf.Content = _loc.Get("center.preview.pdf");
        BtnPreviewHtml.Content = _loc.Get("center.preview.html");
        TxtPreviewLoading.Text = _loc.Get("center.preview.loading");
        BtnZoomIn.ToolTip = _loc.Get("center.zoomIn");
        BtnZoomOut.ToolTip = _loc.Get("center.zoomOut");
        BtnZoomReset.Content = $"{(int)Math.Round(_zoomFactor * 100)}%";
        BtnCenterCompare.Content = _loc.Get("center.action.compare");
        BtnCenterCompare.ToolTip = _loc.Get("center.compareHint");
        BtnCenterOpenPdf.Content = _loc.Get("center.action.openPdf");
        BtnCenterOpenHtml.Content = _loc.Get("center.action.openHtml");
        BtnCenterOpenFolder.Content = _loc.Get("center.action.openFolder");
        BtnCenterRename.Content = _loc.Get("center.action.rename");
        BtnCenterExport.Content = _loc.Get("center.action.export");
        BtnCenterDelete.Content = _loc.Get("center.action.delete");
        ChkSelectAll.Content = _loc.Get("center.bulk.selectAll");
        BtnBulkDelete.Content = _loc.Get("center.bulk.deleteSelected");
        if (_selectedArchiveEntry is null)
        {
            TxtPreviewStatus.Text = _loc.Get("center.preview.placeholder");
        }

        UpdatePreviewModeButtons();
        RenderArchiveListFiltered();
    }

    public void RefreshArchiveList(string? selectReportId = null)
    {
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

    private void OnItemCheckBoxClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is CheckBox { DataContext: ArchiveListItemViewModel item })
        {
            if (item.IsChecked)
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
        int totalChecked = _checkedReportIds.Count;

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

        BadgeSelectedCount.Visibility = totalChecked > 0 ? Visibility.Visible : Visibility.Collapsed;
        TxtSelectedCount.Text = _loc.Format("center.bulk.selectedCount", totalChecked);
        BtnBulkDelete.IsEnabled = totalChecked > 0;
    }

    private async void OnBulkDelete(object sender, RoutedEventArgs e)
    {
        if (_loc is null || _checkedReportIds.Count == 0) return;

        List<ReportArchiveEntry> targets = _vm.AllEntries
            .Where(r => _checkedReportIds.Contains(r.Id))
            .ToList();

        if (targets.Count == 0)
        {
            _checkedReportIds.Clear();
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

        // Default to 'No' so accidental Enter key never deletes reports
        MessageBoxResult confirm = MessageBox.Show(
            msg,
            _loc.Get("center.bulk.deleteConfirmTitle"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        if (confirm != MessageBoxResult.Yes) return;

        ReleasePreviewFileLock();
        await Task.Delay(120);

        try
        {
            (int deletedCount, int notFoundCount) = _vm.DeleteBatch(_outputDirectory, targets.Select(t => t.Id));
            _checkedReportIds.Clear();
            _selectedArchiveEntry = null;
            RefreshArchiveList();
            await LoadSelectedPreviewAsync();

            if (deletedCount == 0)
            {
                MessageBox.Show(_loc.Get("center.bulk.deleteNoneFound"), _loc.Get("center.bulk.deleteConfirmTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else if (notFoundCount > 0)
            {
                MessageBox.Show(_loc.Format("center.bulk.deletePartial", deletedCount, notFoundCount), _loc.Get("center.bulk.deleteConfirmTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            App.Logger.Error("ReportCenter", "Failed to bulk delete archived reports.", ex);
            MessageBox.Show(_loc.Get("center.bulk.deleteFailed"), _loc.Get("center.bulk.deleteConfirmTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public void Dispose()
    {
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
        }
        else
        {
            ColHeaderSearch.Width = GridLength.Auto;
            Grid.SetRow(PanelHeaderSearch, 0);
            Grid.SetColumn(PanelHeaderSearch, 1);
            PanelHeaderSearch.Margin = new Thickness(0);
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
        TxtSearchPlaceholder.Visibility = string.IsNullOrEmpty(TxtSearchReports.Text) ? Visibility.Visible : Visibility.Collapsed;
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
            TxtSelectedReportMeta.Text = $"{item.DeviceAndTypeText} · {item.DateText} · {item.LocationTooltip}";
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
        BtnCenterOpenPdf.IsEnabled = hasPdf;
        BtnCenterOpenHtml.IsEnabled = hasHtml;
        BtnCenterOpenFolder.IsEnabled = hasEntry;
        BtnCenterRename.IsEnabled = hasEntry;
        BtnCenterExport.IsEnabled = hasEntry && (hasPdf || hasHtml || hasJson || (!string.IsNullOrWhiteSpace(entry!.DocxPath) && File.Exists(entry.DocxPath)));
        BtnCenterDelete.IsEnabled = hasEntry;

        BtnPreviewPdf.IsEnabled = hasPdf;
        BtnPreviewHtml.IsEnabled = hasHtml;
        UpdatePreviewModeButtons();
    }

    private void UpdatePreviewModeButtons()
    {
        Brush activeBg = (TryFindResource("PrimaryBrush") as Brush) ?? Brushes.RoyalBlue;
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
            if (PreviewWebView.CoreWebView2 is not null)
            {
                CoreWebView2 core = PreviewWebView.CoreWebView2;
                core.Settings.AreDefaultContextMenusEnabled = true;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsStatusBarEnabled = false;

                // Hardened preview guard: allow ONLY about:blank and the exact validated local report file URI
                core.NavigationStarting += (_, navArgs) =>
                {
                    string uri = navArgs.Uri ?? string.Empty;
                    bool allowed = uri.Equals("about:blank", StringComparison.OrdinalIgnoreCase) ||
                                   (!string.IsNullOrWhiteSpace(_allowedPreviewUri) &&
                                    uri.StartsWith(_allowedPreviewUri, StringComparison.OrdinalIgnoreCase));
                    if (!allowed)
                    {
                        navArgs.Cancel = true;
                    }
                };
                core.NewWindowRequested += (_, winArgs) => winArgs.Handled = true;
                core.NavigationCompleted += (_, _) =>
                {
                    Dispatcher.Invoke(() => TxtPreviewLoading.Visibility = Visibility.Collapsed);
                };
            }

            _webViewInitialized = true;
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
        if (_loc is null) return;
        if (_selectedArchiveEntry is null)
        {
            ShowPreviewFallback(_loc.Get("center.preview.placeholder"));
            return;
        }

        string? pdfPath = _selectedArchiveEntry.PdfPath;
        string? htmlPath = _selectedArchiveEntry.HtmlPath;

        bool pdfExists = !string.IsNullOrWhiteSpace(pdfPath) && PdfReportGenerator.IsValidPdfFile(pdfPath);
        bool htmlExists = !string.IsNullOrWhiteSpace(htmlPath) && File.Exists(htmlPath);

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
        if (_selectedArchiveEntry is null || _loc is null) return;
        var win = new ReportDiffWindow(_loc, _selectedArchiveEntry, _vm.AllEntries)
        {
            Owner = Window.GetWindow(this)
        };
        win.ShowDialog();
    }

    private void OnCenterOpenPdf(object sender, RoutedEventArgs e)
    {
        if (!TryOpenFileWithWarn(_selectedArchiveEntry?.PdfPath)) RefreshArchiveList();
    }

    private void OnCenterOpenHtml(object sender, RoutedEventArgs e)
    {
        if (!TryOpenFileWithWarn(_selectedArchiveEntry?.HtmlPath)) RefreshArchiveList();
    }

    private void OnCenterOpenFolder(object sender, RoutedEventArgs e)
    {
        if (_selectedArchiveEntry is null) return;
        string? fileToSelect = File.Exists(_selectedArchiveEntry.PdfPath) ? _selectedArchiveEntry.PdfPath
            : File.Exists(_selectedArchiveEntry.HtmlPath) ? _selectedArchiveEntry.HtmlPath
            : null;

        if (!string.IsNullOrWhiteSpace(fileToSelect))
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{fileToSelect}\"",
                    UseShellExecute = true
                });
                return;
            }
            catch
            {
                // Fall back to directory open
            }
        }

        string dir = Directory.Exists(_selectedArchiveEntry.OutputDirectory) ? _selectedArchiveEntry.OutputDirectory : _outputDirectory;
        if (Directory.Exists(dir))
        {
            try { Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true }); } catch { /* ignore */ }
        }
    }

    private async void OnCenterRename(object sender, RoutedEventArgs e)
    {
        if (_selectedArchiveEntry is null || _loc is null) return;
        var dlg = new RenameReportDialog(_loc, _selectedArchiveEntry.DisplayName)
        {
            Owner = Window.GetWindow(this)
        };
        if (dlg.ShowDialog() != true || string.IsNullOrWhiteSpace(dlg.NewDisplayName)) return;

        ReleasePreviewFileLock();
        await Task.Delay(120);

        try
        {
            ReportArchiveEntry? updated = _vm.Rename(_outputDirectory, _selectedArchiveEntry.Id, dlg.NewDisplayName);
            RefreshArchiveList(updated?.Id);
            await LoadSelectedPreviewAsync();
        }
        catch (Exception ex)
        {
            App.Logger.Error("ReportCenter", "Failed to rename archived report.", ex);
            MessageBox.Show(_loc.Get("error.unexpectedMessage"), _loc.Get("center.renameTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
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
                MessageBox.Show(_loc.Format("center.exportSuccess", copied), _loc.Get("center.action.export"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show(_loc.Get("center.missingFileWarn"), _loc.Get("center.action.export"), MessageBoxButton.OK, MessageBoxImage.Warning);
                RefreshArchiveList();
            }
        }
        catch (Exception ex)
        {
            App.Logger.Error("ReportCenter", "Failed to export archived report.", ex);
            MessageBox.Show(_loc.Get("error.outputNotWritable"), _loc.Get("center.action.export"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void OnCenterDelete(object sender, RoutedEventArgs e)
    {
        if (_selectedArchiveEntry is null || _loc is null) return;
        MessageBoxResult confirm = MessageBox.Show(
            _loc.Format("center.deleteConfirmMsg", _selectedArchiveEntry.DisplayName),
            _loc.Get("center.deleteConfirmTitle"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes) return;

        string idToDelete = _selectedArchiveEntry.Id;
        ReleasePreviewFileLock();
        await Task.Delay(120);

        try
        {
            _vm.Delete(_outputDirectory, idToDelete);
            _selectedArchiveEntry = null;
            RefreshArchiveList();
            await LoadSelectedPreviewAsync();
        }
        catch (Exception ex)
        {
            App.Logger.Error("ReportCenter", "Failed to delete archived report.", ex);
            MessageBox.Show(_loc.Get("error.unexpectedMessage"), _loc.Get("center.deleteConfirmTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private bool TryOpenFileWithWarn(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            if (_loc is not null)
            {
                MessageBox.Show(_loc.Get("center.missingFileWarn"), _loc.Get("center.title"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            App.Logger.Error("AppLifecycle", "Failed to open archived report file.", ex);
        }
        return true;
    }
}
