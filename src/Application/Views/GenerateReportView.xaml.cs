using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.DataCollection;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.App.Views;

public partial class GenerateReportView : UserControl, IDisposable
{
    private ILocalizer? _loc;
    private UserPreferences? _prefs;
    private bool _isAdmin;
    private string _outputDirectory = string.Empty;
    private CancellationTokenSource? _cts;
    private FullDeviceReport? _lastReport;
    private bool _isRunning;
    private bool _syncingOptionToggles;

    public bool IsRunning => _isRunning;
    public FullDeviceReport? LastGeneratedReport => _lastReport;

    public event Action? OpenSettingsRequested;
    public event Action<bool>? RunningStateChanged;
    public event Action<FullDeviceReport>? ReportGenerated;
    public event Action<string?>? OpenReportInCenterRequested;
    public event Action? RequestHostWindowClose;

    public GenerateReportView()
    {
        InitializeComponent();
    }

    public void Initialize(ILocalizer localizer, UserPreferences prefs, string outputDirectory, bool isAdmin)
    {
        _loc = localizer;
        _prefs = prefs;
        _outputDirectory = outputDirectory;
        _isAdmin = isAdmin;
        ApplyLocalization();
    }

    public void UpdateOutputDirectory(string outputDirectory)
    {
        _outputDirectory = outputDirectory;
        TxtOutputPath.Text = _outputDirectory;
        TxtOutputPath.ToolTip = _outputDirectory;
        UpdateArchiveHealthIndicator();
    }

    private void UpdateArchiveHealthIndicator()
    {
        bool ok = !string.IsNullOrWhiteSpace(_outputDirectory) && Directory.Exists(_outputDirectory);
        string brushKey = ok ? "SuccessBrush" : "WarningBrush";
        if (TryFindResource(brushKey) is Brush b)
        {
            DotArchiveHealth.Fill = b;
        }
    }

    private static List<string> ParseBullets(string raw) =>
        raw.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim().TrimStart('•', '-', ' ').Trim())
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .ToList();

    private void OnViewSizeChanged(object sender, SizeChangedEventArgs e)
    {
        double w = e.NewSize.Width;

        // Responsive mode card columns: 3 wide, 2 medium/half-screen, 1 narrow
        int cols = w >= 940 ? 3 : (w >= 650 ? 2 : 1);
        if (GridModeCards.Columns != cols)
        {
            GridModeCards.Columns = cols;
        }

        // Responsive output path max width
        TxtOutputPath.MaxWidth = Math.Max(180, Math.Min(680, w - 420));

        // Handover drawer: 4 fields per row on wide windows, 2 per row on half-screen / narrow windows
        int handoverCols = w >= 820 ? 4 : 2;
        if (GridHandoverFields.Columns != handoverCols)
        {
            GridHandoverFields.Columns = handoverCols;
        }
    }

    private void OnQuickOpenFolder(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_outputDirectory)) return;
        try
        {
            if (!Directory.Exists(_outputDirectory)) Directory.CreateDirectory(_outputDirectory);
            Process.Start(new ProcessStartInfo { FileName = _outputDirectory, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            App.Logger.Error("AppLifecycle", "Failed to open archive folder.", ex);
        }
    }

    public void ApplyLocalization()
    {
        if (_loc is null) return;

        TxtHomeTitle.Text = _loc.Get("home.title");
        TxtHomeSubtitle.Text = _loc.Get("home.subtitle");
        TxtPrivilegeBadge.Text = _isAdmin ? _loc.Get("home.privilegeAdmin") : _loc.Get("home.privilegeStandard");
        UpdatePrivilegeBrush();
        TxtOutputLabel.Text = _loc.Get("home.outputPathLabel");
        TxtOutputPath.Text = _outputDirectory;
        TxtOutputPath.ToolTip = _outputDirectory;
        BtnQuickOpenFolder.Content = _loc.Get("settings.openFolder");
        BtnQuickChangeFolder.Content = _loc.Get("home.changeFolder");
        UpdateArchiveHealthIndicator();

        TxtOnePageTitle.Text = _loc.Get("mode.onePage.title");
        TxtOnePageBadge.Text = _loc.Get("mode.onePage.badge");
        TxtOnePageDesc.Text = _loc.Get("mode.onePage.desc");
        ListOnePageFeatures.ItemsSource = ParseBullets(_loc.Get("mode.onePage.bullets"));
        BtnStartOnePage.Content = _loc.Get("mode.onePage.button");

        TxtStandardTitle.Text = _loc.Get("mode.standard.title");
        TxtStandardBadge.Text = _loc.Get("mode.standard.badge");
        TxtStandardDesc.Text = _loc.Get("mode.standard.desc");
        ListStandardFeatures.ItemsSource = ParseBullets(_loc.Get("mode.standard.bullets"));
        BtnStartStandard.Content = _loc.Get("mode.standard.button");

        TxtAdvancedTitle.Text = _loc.Get("mode.advanced.title");
        TxtAdvancedBadge.Text = _loc.Get("mode.advanced.badge");
        TxtAdvancedDesc.Text = _loc.Get("mode.advanced.desc");
        ListAdvancedFeatures.ItemsSource = ParseBullets(_loc.Get("mode.advanced.bullets"));
        BtnStartAdvanced.Content = _loc.Get("mode.advanced.button");

        TxtProgressTitle.Text = _loc.Get("progress.title");
        TxtWarningsHeading.Text = _loc.Get("progress.warningsTitle");
        BtnCancelRun.Content = _loc.Get("progress.cancel");

        TxtResultTitle.Text = _loc.Get("result.title");
        TxtResultSubtitle.Text = _loc.Get("result.subtitle");
        TxtResultFolderLabel.Text = _loc.Get("result.folderLabel");
        TxtResultFilesLabel.Text = _loc.Get("result.filesLabel");
        TxtResultScoreLabel.Text = _loc.Get("result.scoreLabel") + ":";
        TxtResultCoverageLabel.Text = _loc.Get("health.dataCoverage") + ":";
        BtnOpenPdf.Content = _loc.Get("result.openPdf");
        BtnOpenHtml.Content = _loc.Get("result.openHtml");
        BtnViewInCenter.Content = _loc.Get("result.viewInCenter");
        BtnOpenJson.Content = _loc.Get("result.openJson");
        BtnOpenDocx.Content = _loc.Get("result.openDocx");
        BtnOpenCsv.Content = _loc.Get("result.openCsv");
        BtnOpenFolder.Content = _loc.Get("result.openFolder");
        BtnCopyFolderPath.Content = _loc.Get("result.copyPath");
        BtnNewReport.Content = _loc.Get("result.newReport");
        TxtQuickOptionsLabel.Text = _loc.Get("home.optionsLabel");
        TglIncludeSoftware.Content = _loc.Get("home.toggle.software");
        TglIncludeSoftware.ToolTip = _loc.Get("home.toggle.softwareTip");
        TglMaskSensitive.Content = _loc.Get("home.toggle.masked");
        TglMaskSensitive.ToolTip = _loc.Get("home.toggle.maskedTip");
        TglIncludeDocx.Content = _loc.Get("home.toggle.docx");
        TglIncludeDocx.ToolTip = _loc.Get("home.toggle.docxTip");
        TglHandoverDetails.Content = _loc.Get("home.toggle.handover");
        TglHandoverDetails.ToolTip = _loc.Get("home.toggle.handoverTip");

        TxtHandoverSectionTitle.Text = _loc.Get("handover.panelTitle");
        TxtHandoverSectionHint.Text = _loc.Get("handover.panelHint");
        TxtHandoverCondLabel.Text = _loc.Get("handover.physicalCondition");
        TxtHandoverTechLabel.Text = _loc.Get("handover.technicianName");
        TxtHandoverAssetLabel.Text = _loc.Get("handover.assetTag");
        TxtHandoverAssignedLabel.Text = _loc.Get("handover.assignedTo");
        TxtHandoverNotesLabel.Text = _loc.Get("handover.notes");
        BtnClearHandover.Content = _loc.Get("handover.clear");

        int prevCondIdx = CmbPhysicalCondition.SelectedIndex;
        // ComboBoxItem (Content = label, Tag = code): the themed ComboBox template renders SelectionBoxItem directly,
        // so DisplayMemberPath-based KeyValuePair items would show raw "[Key, Value]" text in the closed box.
        CmbPhysicalCondition.Items.Clear();
        foreach ((string code, string key) in new[]
        {
            (string.Empty, "handover.condition.unspecified"),
            ("Good", "handover.condition.good"),
            ("MinorWear", "handover.condition.minorWear"),
            ("Damaged", "handover.condition.damaged")
        })
        {
            CmbPhysicalCondition.Items.Add(new ComboBoxItem { Content = _loc.Get(key), Tag = code });
        }
        CmbPhysicalCondition.SelectedIndex = prevCondIdx >= 0 ? prevCondIdx : 0;

        RefreshActiveOptionBadges();
    }

    public void RefreshActiveOptionBadges()
    {
        if (_prefs is null) return;
        // Guard: setting IsChecked raises Checked/Unchecked, which must not write half-synced values back to preferences
        _syncingOptionToggles = true;
        try
        {
            TglIncludeSoftware.IsChecked = _prefs.IncludeInstalledSoftware;
            TglMaskSensitive.IsChecked = _prefs.MaskSensitiveData;
            TglIncludeDocx.IsChecked = _prefs.IncludeDocx;
        }
        finally
        {
            _syncingOptionToggles = false;
        }
        string docxSuffix = _prefs.IncludeDocx ? " · DOCX" : string.Empty;
        TxtOnePageOutputs.Text = "PDF · HTML · JSON · CSV";
        TxtStandardOutputs.Text = $"PDF · HTML · JSON · CSV{docxSuffix}";
        TxtAdvancedOutputs.Text = $"PDF · HTML · JSON · CSV{docxSuffix}";
    }

    private void OnQuickOptionToggled(object sender, RoutedEventArgs e)
    {
        if (_prefs is null || _isRunning || _syncingOptionToggles) return;
        _prefs.IncludeInstalledSoftware = TglIncludeSoftware.IsChecked == true;
        _prefs.MaskSensitiveData = TglMaskSensitive.IsChecked == true;
        _prefs.IncludeDocx = TglIncludeDocx.IsChecked == true;
        _prefs.Save();
        RefreshActiveOptionBadges();
    }

    private void OnHandoverToggleChanged(object sender, RoutedEventArgs e)
    {
        PanelHandoverDrawer.Visibility = TglHandoverDetails.IsChecked == true
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void OnClearHandover(object sender, RoutedEventArgs e)
    {
        CmbPhysicalCondition.SelectedIndex = 0;
        TxtTechnicianName.Clear();
        TxtAssetTag.Clear();
        TxtAssignedTo.Clear();
        TxtHandoverNotes.Clear();
    }

    private CorporateHandoverMetadata? BuildHandoverMetadata()
    {
        string cond = (CmbPhysicalCondition.SelectedItem as ComboBoxItem)?.Tag as string ?? string.Empty;
        var metadata = new CorporateHandoverMetadata
        {
            PhysicalCondition = cond,
            TechnicianName = TxtTechnicianName.Text.Trim(),
            AssetTag = TxtAssetTag.Text.Trim(),
            AssignedTo = TxtAssignedTo.Text.Trim(),
            Notes = TxtHandoverNotes.Text.Trim()
        };
        return metadata.HasAnyValue ? metadata : null;
    }

    public void UpdatePrivilegeBrush()
    {
        string key = _isAdmin ? "SuccessBrush" : "WarningBrush";
        if (TryFindResource(key) is Brush b)
        {
            TxtPrivilegeBadge.Foreground = b;
        }
    }

    private bool _isHostClosing;

    public void CancelIfRunning(bool isHostClosing = false)
    {
        _isHostClosing = isHostClosing;
        _cts?.Cancel();
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        GC.SuppressFinalize(this);
    }

    public async Task ExecuteReportAsync(
        ReportMode mode,
        bool skipUacPrompt,
        bool? overrideIncludeSoftware = null,
        bool? overrideIncludeDocx = null,
        bool? overrideMaskSensitive = null,
        bool? overrideEnableNetworkProbe = null)
    {
        if (_isRunning || _loc is null || _prefs is null) return;

        // Fail fast if destination folder is inaccessible/read-only before prompting for UAC
        try
        {
            _outputDirectory = PathSecurity.ValidateOutputDirectory(_outputDirectory);
        }
        catch (Exception ex)
        {
            App.Logger.Warning("ReportGeneration", $"Output directory validation failed: {ex.GetType().Name}");
            MessageBox.Show(_loc.Get("error.outputNotWritable"), _loc.Get("result.errorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        bool includeSoftware = overrideIncludeSoftware ?? _prefs.IncludeInstalledSoftware;
        bool includeDocx = overrideIncludeDocx ?? _prefs.IncludeDocx;
        bool maskSensitive = overrideMaskSensitive ?? _prefs.MaskSensitiveData;
        bool enableNetProbe = overrideEnableNetworkProbe ?? _prefs.EnableNetworkProbe;

        if (!_isAdmin && !skipUacPrompt)
        {
            Window? owner = Window.GetWindow(this);
            MessageBoxResult choice = owner is not null
                ? MessageBox.Show(owner, _loc.Get("uac.message"), _loc.Get("uac.title"), MessageBoxButton.YesNoCancel, MessageBoxImage.Information)
                : MessageBox.Show(_loc.Get("uac.message"), _loc.Get("uac.title"), MessageBoxButton.YesNoCancel, MessageBoxImage.Information);

            if (choice == MessageBoxResult.Cancel) return;

            if (choice == MessageBoxResult.Yes)
            {
                if (ElevationHelper.TryRestartElevated(_loc.LanguageCode, mode, _outputDirectory, autoRun: true, includeSoftware, includeDocx, maskSensitive, enableNetProbe))
                {
                    RequestHostWindowClose?.Invoke();
                    return;
                }

                MessageBox.Show(_loc.Get("uac.deniedInfo"), _loc.Get("app.name"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        _isHostClosing = false;
        _isRunning = true;
        RunningStateChanged?.Invoke(true);
        ShowPanel(PanelProgress);
        ListWarnings.Items.Clear();
        ProgressBarMain.Value = 0;
        TxtCurrentStep.Text = _loc.Get("progress.step.init");
        TxtStepCounter.Text = string.Empty;
        BtnCancelRun.IsEnabled = true;
        BtnCancelRun.Content = _loc.Get("progress.cancel");

        _cts?.Dispose();
        _cts = new CancellationTokenSource();

        var wmi = new WmiClient(App.Logger);
        var runStopwatch = Stopwatch.StartNew();
        var htmlGen = new HtmlReportGenerator();
        var orchestrator = new ReportOrchestrator(
            new WindowsCoreInventoryCollector(wmi),
            new WindowsPeripheralCollector(wmi),
            new WindowsHealthTelemetryCollector(wmi),
            new HealthEvaluator(),
            htmlGen,
            new DocxReportGenerator(),
            new CsvReportGenerator(),
            new PdfReportGenerator(htmlGen),
            new JsonReportGenerator(),
            App.Logger);

        var options = new ReportOptions
        {
            Mode = mode,
            LanguageCode = _loc.LanguageCode,
            OutputDirectory = _outputDirectory,
            IsAdministrator = _isAdmin,
            TargetUser = ElevationHelper.GetCurrentUserDisplay(),
            ComputerName = Environment.MachineName,
            UseStructuredArchive = true,
            IncludeDocx = includeDocx,
            IncludeInstalledSoftware = includeSoftware,
            MaskSensitiveData = maskSensitive,
            EnableNetworkProbe = enableNetProbe,
            Handover = BuildHandoverMetadata()
        };

        var progress = new Progress<ReportProgress>(p =>
        {
            ProgressBarMain.Value = p.Percent;
            TxtCurrentStep.Text = p.StepMessage;
            TxtStepCounter.Text = _loc.Format("progress.stepCounter", p.CurrentStep, p.TotalSteps);
            if (p.LatestWarning is not null)
            {
                ListWarnings.Items.Add($"[{p.LatestWarning.Category}] {p.LatestWarning.FieldName}: {p.LatestWarning.Reason}");
            }
        });

        try
        {
            App.Logger.Info("ReportGeneration", $"Starting report generation (Mode={mode}, Lang={_loc.LanguageCode}, Admin={_isAdmin}, Docx={includeDocx}, Software={includeSoftware}).");
            FullDeviceReport report = await orchestrator.RunAsync(options, _loc, progress, _cts.Token);
            _lastReport = report;

            foreach (CollectionWarning w in report.Warnings)
            {
                ListWarnings.Items.Add($"[{w.Category}] {w.FieldName}: {w.Reason}");
                if (w.Category.Equals("PDF", StringComparison.OrdinalIgnoreCase))
                {
                    App.Logger.Warning("PdfExport", $"{w.FieldName}: {w.Reason}");
                }
            }

            runStopwatch.Stop();
            App.Logger.RecordMetric($"ReportGeneration:{mode}", runStopwatch.ElapsedMilliseconds, succeeded: true, context: $"Warnings={report.Warnings.Count}");
            App.Logger.Info("ReportGeneration", $"Report generation completed successfully (Warnings={report.Warnings.Count}, SoftwareCount={report.Core.InstalledSoftware.Count}).", eventId: "REPORT_GEN_OK");
            DisplayResult(report);
            ReportGenerated?.Invoke(report);
        }
        catch (OperationCanceledException)
        {
            App.Logger.Info("ReportGeneration", "Report generation canceled.");
            if (!_isHostClosing)
            {
                MessageBox.Show(_loc.Get("result.canceledMessage"), _loc.Get("result.canceledTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
                ShowPanel(PanelHome);
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            App.Logger.Error("ReportGeneration", "Output directory access denied.", ex);
            MessageBox.Show(_loc.Get("error.outputNotWritable"), _loc.Get("result.errorTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
            ShowPanel(PanelHome);
        }
        catch (Exception ex)
        {
            App.Logger.Error("ReportGeneration", "Unexpected error during report generation.", ex);
            MessageBox.Show(_loc.Get("error.unexpectedMessage"), _loc.Get("result.errorTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
            ShowPanel(PanelHome);
        }
        finally
        {
            wmi.ClearCache();
            _isRunning = false;
            RunningStateChanged?.Invoke(false);
        }
    }

    private void DisplayResult(FullDeviceReport report)
    {
        if (_loc is null) return;

        TxtResultFolderValue.Text = report.Files.OutputDirectory;

        bool hasPdf = !string.IsNullOrWhiteSpace(report.Files.PdfPath) && File.Exists(report.Files.PdfPath);
        bool hasJson = !string.IsNullOrWhiteSpace(report.Files.JsonPath) && File.Exists(report.Files.JsonPath);
        bool hasDocx = !string.IsNullOrWhiteSpace(report.Files.DocxPath) && File.Exists(report.Files.DocxPath);
        bool hasCsv = !string.IsNullOrWhiteSpace(report.Files.CsvPath) && File.Exists(report.Files.CsvPath);

        if (!hasPdf && !string.IsNullOrWhiteSpace(report.Files.PdfSkippedReason))
        {
            PdfSkippedBanner.Visibility = Visibility.Visible;
            TxtPdfSkippedNotice.Text = report.Files.PdfSkippedReason;
        }
        else
        {
            PdfSkippedBanner.Visibility = Visibility.Collapsed;
        }

        TxtPdfFile.Visibility = hasPdf ? Visibility.Visible : Visibility.Collapsed;
        TxtPdfFile.Text = hasPdf ? $"PDF:  {report.Files.PdfPath}" : string.Empty;
        BtnOpenPdf.Visibility = hasPdf ? Visibility.Visible : Visibility.Collapsed;

        TxtHtmlFile.Text = $"HTML: {report.Files.HtmlPath}";

        TxtJsonFile.Visibility = hasJson ? Visibility.Visible : Visibility.Collapsed;
        TxtJsonFile.Text = hasJson ? $"JSON: {report.Files.JsonPath}" : string.Empty;
        BtnOpenJson.Visibility = hasJson ? Visibility.Visible : Visibility.Collapsed;

        TxtDocxFile.Visibility = hasDocx ? Visibility.Visible : Visibility.Collapsed;
        TxtDocxFile.Text = hasDocx ? $"DOCX: {report.Files.DocxPath}" : string.Empty;
        BtnOpenDocx.Visibility = hasDocx ? Visibility.Visible : Visibility.Collapsed;

        TxtCsvFile.Visibility = hasCsv ? Visibility.Visible : Visibility.Collapsed;
        TxtCsvFile.Text = hasCsv ? $"CSV:  {report.Files.CsvPath}" : string.Empty;
        BtnOpenCsv.Visibility = hasCsv ? Visibility.Visible : Visibility.Collapsed;

        TxtResultWarningsCount.Text = _loc.Format("result.warningsCount", report.Warnings.Count);

        if (report.Health is not null)
        {
            ScoreSummaryBox.Visibility = Visibility.Visible;
            TxtResultScoreValue.Text = $"{report.Health.OverallScore} / 100 ({report.Health.ScoreBandLabel})";
            TxtResultCoverageValue.Text = report.Health.DataCoverageSummary;
        }
        else
        {
            ScoreSummaryBox.Visibility = Visibility.Collapsed;
        }

        ShowPanel(PanelResult);
    }

    private void OnChangeFolderClicked(object sender, RoutedEventArgs e) => OpenSettingsRequested?.Invoke();
    private async void OnStartOnePage(object sender, RoutedEventArgs e) => await ExecuteReportAsync(ReportMode.OnePageSummary, skipUacPrompt: false);
    private async void OnStartStandard(object sender, RoutedEventArgs e) => await ExecuteReportAsync(ReportMode.Standard, skipUacPrompt: false);
    private async void OnStartAdvanced(object sender, RoutedEventArgs e) => await ExecuteReportAsync(ReportMode.Advanced, skipUacPrompt: false);

    private void OnCancelRun(object sender, RoutedEventArgs e)
    {
        if (_loc is null) return;
        BtnCancelRun.IsEnabled = false;
        BtnCancelRun.Content = _loc.Get("progress.canceling");
        _cts?.Cancel();
    }

    private void OnOpenPdf(object sender, RoutedEventArgs e) => TryOpenFile(_lastReport?.Files.PdfPath);
    private void OnOpenHtml(object sender, RoutedEventArgs e) => TryOpenFile(_lastReport?.Files.HtmlPath);
    private void OnOpenJson(object sender, RoutedEventArgs e) => TryOpenFile(_lastReport?.Files.JsonPath);
    private void OnOpenDocx(object sender, RoutedEventArgs e) => TryOpenFile(_lastReport?.Files.DocxPath);
    private void OnOpenCsv(object sender, RoutedEventArgs e) => TryOpenFile(_lastReport?.Files.CsvPath);
    private void OnViewLastInCenter(object sender, RoutedEventArgs e) => OpenReportInCenterRequested?.Invoke(_lastReport?.Files.ReportId);
    private void OnBackHome(object sender, RoutedEventArgs e) => ShowHome();

    public void ShowHome()
    {
        if (_isRunning) return;
        ShowPanel(PanelHome);
    }

    public void OnArchivedReportsDeleted(IReadOnlyCollection<string> deletedReportIds)
    {
        if (deletedReportIds is null || deletedReportIds.Count == 0) return;
        if (_lastReport is not null &&
            deletedReportIds.Any(id => string.Equals(id, _lastReport.Files.ReportId, StringComparison.OrdinalIgnoreCase)))
        {
            _lastReport = null;
            if (!_isRunning)
            {
                ShowPanel(PanelHome);
            }
        }
    }

    private async void OnCopyFolderPath(object sender, RoutedEventArgs e)
    {
        string? dir = _lastReport?.Files.OutputDirectory;
        if (string.IsNullOrWhiteSpace(dir) || _loc is null) return;
        try
        {
            Clipboard.SetText(dir);
            BtnCopyFolderPath.Content = _loc.Get("result.copied");
            await Task.Delay(1600);
            BtnCopyFolderPath.Content = _loc.Get("result.copyPath");
        }
        catch
        {
            // Ignore clipboard contention
        }
    }

    private void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        string? dir = _lastReport?.Files.OutputDirectory;
        if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                App.Logger.Error("AppLifecycle", "Failed to open output folder.", ex);
            }
        }
    }

    private static void TryOpenFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
        try
        {
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            App.Logger.Error("AppLifecycle", "Failed to open report file.", ex);
        }
    }

    private void ShowPanel(UIElement panel)
    {
        PanelHome.Visibility = panel == PanelHome ? Visibility.Visible : Visibility.Collapsed;
        PanelProgress.Visibility = panel == PanelProgress ? Visibility.Visible : Visibility.Collapsed;
        PanelResult.Visibility = panel == PanelResult ? Visibility.Visible : Visibility.Collapsed;
    }
}
