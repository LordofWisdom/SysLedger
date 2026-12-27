using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ITDeviceReporting.Core.Handover;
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
    private bool _skipElevationPrompt;
    private ReportArchiveEntry? _latestEntry;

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

        // Reports: 3 beside each other, 2 on half a screen, 1 on narrow windows
        int cols = w >= 940 ? 3 : (w >= 650 ? 2 : 1);
        if (GridModeCards.Columns != cols)
        {
            GridModeCards.Columns = cols;
            for (int i = 0; i < GridModeCards.Children.Count; i++)
            {
                ((Border)GridModeCards.Children[i]).BorderThickness = new Thickness(i % cols == 0 ? 0 : 1, i < cols ? 0 : 1, 0, 0);
            }
        }

        int optionCols = w >= 1040 ? 4 : (w >= 560 ? 2 : 1);
        if (GridOptions.Columns != optionCols)
        {
            GridOptions.Columns = optionCols;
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

    /// <summary>The three-step guide helps before the first report. Later it only takes the room of the report cards.</summary>
    public void ShowGuide(bool show) => PanelHowItWorks.Visibility = show ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Most people come back for the report they just made, so the home screen leads straight to it.</summary>
    public void ShowLatest(ReportArchiveEntry? entry)
    {
        _latestEntry = entry;
        PanelLatest.Visibility = entry is null ? Visibility.Collapsed : Visibility.Visible;
        if (entry is null || _loc is null) return;
        TxtLatestLabel.Text = $"{_loc.Get("home.latest")} · {entry.CreatedAt.ToLocalTime().ToString("g", CultureInfo.GetCultureInfo(_loc.LanguageCode))}";
        TxtLatestName.Text = entry.DisplayName;
        BtnShowLatest.Content = _loc.Get("home.latestShow");
    }

    private void OnShowLatest(object sender, RoutedEventArgs e) => OpenReportInCenterRequested?.Invoke(_latestEntry?.Id);

    private void OnQuickOpenFolder(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_outputDirectory)) return;
        try
        {
            if (!Directory.Exists(_outputDirectory)) Directory.CreateDirectory(_outputDirectory);
            ShellLauncher.Open(_outputDirectory);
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
        TxtHowTitle.Text = _loc.Get("home.how.title");
        TxtHowStep1.Text = _loc.Get("home.how.step1");
        TxtHowStep2.Text = _loc.Get("home.how.step2");
        TxtHowStep3.Text = _loc.Get("home.how.step3");
        TxtPrivilegeBadge.Text = _loc.Get(_isAdmin ? "home.privilege.adminShort" : "home.privilege.standardShort");
        PanelPrivilege.ToolTip = _loc.Get(_isAdmin ? "home.privilege.adminTip" : "home.privilege.standardTip");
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
        TxtResultFilesLabel.Text = _loc.Get("result.filesLabel");
        TxtResultScoreLabel.Text = _loc.Get("result.scoreLabel");
        TxtResultCoverageLabel.Text = _loc.Get("health.dataCoverage");
        TxtResultWarningsLabel.Text = _loc.Get("result.warningsLabel");
        TxtResultWarningsHint.Text = _loc.Get("result.warningsHint");
        TglResultWarnings.Content = _loc.Get("result.warningsShow");
        BtnOpenReport.Content = _loc.Get("result.openReport");
        BtnViewInCenter.Content = _loc.Get("result.viewInCenter");
        BtnCreateHandover.Content = _loc.Get("result.createHandover");
        BtnOpenFolder.Content = _loc.Get("result.openFolder");
        BtnCopyFolderPath.Content = _loc.Get("result.copyPath");
        BtnNewReport.Content = _loc.Get("result.newReport");
        TxtQuickOptionsLabel.Text = _loc.Get("home.optionsLabel");
        TglIncludeSoftware.ToolTip = _loc.Get("home.toggle.softwareTip");
        TglMaskSensitive.ToolTip = _loc.Get("home.toggle.maskedTip");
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
        if (_lastReport is not null) FillResult(_lastReport);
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
        ShowOptionState(TglIncludeSoftware, "home.toggle.software");
        ShowOptionState(TglMaskSensitive, "home.toggle.masked");
        ShowOptionState(TglIncludeDocx, "home.toggle.docx");
        string docxSuffix = _prefs.IncludeDocx ? " · DOCX" : string.Empty;
        TxtOnePageOutputs.Text = "PDF · HTML · JSON · CSV";
        TxtStandardOutputs.Text = $"PDF · HTML · JSON · CSV{docxSuffix}";
        TxtAdvancedOutputs.Text = $"PDF · HTML · JSON · CSV{docxSuffix}";
    }

    /// <summary>Writes On / Off on the button, so the state does not depend on its color. Screen readers announce the state themselves.</summary>
    private void ShowOptionState(System.Windows.Controls.Primitives.ToggleButton option, string labelKey)
    {
        string label = _loc!.Get(labelKey);
        option.Content = _loc.Format(option.IsChecked == true ? "home.toggle.on" : "home.toggle.off", label);
        System.Windows.Automation.AutomationProperties.SetName(option, label);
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
            IconPrivilege.Fill = b;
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
            AppDialog.Inform(this, _loc, _loc.Get("result.errorTitle"), _loc.Get("error.outputNotWritable"), DialogKind.Warning);
            return;
        }

        bool includeSoftware = overrideIncludeSoftware ?? _prefs.IncludeInstalledSoftware;
        bool includeDocx = overrideIncludeDocx ?? _prefs.IncludeDocx;
        bool maskSensitive = overrideMaskSensitive ?? _prefs.MaskSensitiveData;
        bool enableNetProbe = overrideEnableNetworkProbe ?? _prefs.EnableNetworkProbe;

        if (!_isAdmin && !skipUacPrompt && !_skipElevationPrompt)
        {
            // Names never go on a command line (other users could see them), so the elevated window starts without them.
            string message = _loc.Get("uac.message");
            if (BuildHandoverMetadata() is not null) message += "\n\n" + _loc.Get("uac.handoverNote");
            DialogAnswer choice = AppDialog.Choose(
                this,
                _loc,
                _loc.Get("uac.title"),
                message,
                _loc.Get("uac.elevate"),
                _loc.Get("uac.continueStandard"),
                _loc.Get("uac.dontAsk"),
                out bool dontAskAgain);

            if (choice == DialogAnswer.Cancel) return;
            _skipElevationPrompt = dontAskAgain && choice == DialogAnswer.Secondary;

            if (choice == DialogAnswer.Primary)
            {
                ElevationResult elevation = ElevationHelper.TryRestartElevated(_loc.LanguageCode, mode, _outputDirectory, autoRun: true, includeSoftware, includeDocx, maskSensitive, enableNetProbe);
                if (elevation == ElevationResult.Started)
                {
                    RequestHostWindowClose?.Invoke();
                    return;
                }

                bool declined = elevation == ElevationResult.Declined;
                if (!declined) App.Logger.Warning("Elevation", "Windows could not start the program as administrator.");
                AppDialog.Inform(
                    this,
                    _loc,
                    _loc.Get(declined ? "uac.declinedTitle" : "uac.failedTitle"),
                    _loc.Get(declined ? "uac.declinedInfo" : "uac.failedInfo"),
                    declined ? DialogKind.Info : DialogKind.Warning);
            }
        }

        _isHostClosing = false;
        _isRunning = true;
        RunningStateChanged?.Invoke(true);
        ShowPanel(PanelProgress);
        ListWarnings.Items.Clear();
        PanelWarnings.Visibility = Visibility.Collapsed;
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
                ListWarnings.Items.Add(DescribeWarning(p.LatestWarning));
                PanelWarnings.Visibility = Visibility.Visible;
            }
        });

        try
        {
            App.Logger.Info("ReportGeneration", $"Starting report generation (Mode={mode}, Lang={_loc.LanguageCode}, Admin={_isAdmin}, Docx={includeDocx}, Software={includeSoftware}).");
            FullDeviceReport report = await orchestrator.RunAsync(options, _loc, progress, _cts.Token);
            _lastReport = report;

            foreach (CollectionWarning w in report.Warnings)
            {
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
                // The user pressed Cancel; the home screen is answer enough.
                ShowPanel(PanelHome);
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            App.Logger.Error("ReportGeneration", "Output directory access denied.", ex);
            AppDialog.Inform(this, _loc, _loc.Get("result.errorTitle"), _loc.Get("error.outputNotWritable"), DialogKind.Warning);
            ShowPanel(PanelHome);
        }
        catch (Exception ex)
        {
            App.Logger.Error("ReportGeneration", "Unexpected error during report generation.", ex);
            AppDialog.Inform(this, _loc, _loc.Get("result.errorTitle"), _loc.Get("error.unexpectedMessage"), DialogKind.Warning);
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
        TglResultWarnings.IsChecked = false;
        FillResult(report);
        ShowPanel(PanelResult);
    }

    private void FillResult(FullDeviceReport report)
    {
        if (_loc is null) return;

        string mode = _loc.Get(report.Mode switch
        {
            ReportMode.OnePageSummary => "center.mode.onePage",
            ReportMode.Advanced => "center.mode.advanced",
            _ => "center.mode.standard",
        });
        TxtResultSubtitle.Text = $"{report.ComputerName} · {mode} · {report.GeneratedAt.ToLocalTime().ToString("g", CultureInfo.GetCultureInfo(_loc.LanguageCode))}";
        TxtResultFolderValue.Text = report.Files.OutputDirectory;
        TxtResultFolderValue.ToolTip = report.Files.OutputDirectory;

        List<ResultFile> files = new (string Format, string? Path)[]
        {
            ("PDF", report.Files.PdfPath),
            ("HTML", report.Files.HtmlPath),
            ("DOCX", report.Files.DocxPath),
            ("JSON", report.Files.JsonPath),
            ("CSV", report.Files.CsvPath),
        }
            .Where(f => !string.IsNullOrWhiteSpace(f.Path) && File.Exists(f.Path))
            .Select(f => new ResultFile(f.Format, Path.GetFileName(f.Path!), f.Path!, _loc.Get("result.openFile"), _loc.Format("result.openFileNamed", f.Format)))
            .ToList();
        ListResultFiles.ItemsSource = files;

        bool pdfMissing = files.All(f => f.Format != "PDF") && !string.IsNullOrWhiteSpace(report.Files.PdfSkippedReason);
        PdfSkippedBanner.Visibility = pdfMissing ? Visibility.Visible : Visibility.Collapsed;
        TxtPdfSkippedNotice.Text = pdfMissing ? report.Files.PdfSkippedReason : string.Empty;

        TxtResultWarningsCount.Text = report.Warnings.Count.ToString(CultureInfo.InvariantCulture);
        ListResultWarnings.ItemsSource = report.Warnings.Select(DescribeWarning).ToList();
        TglResultWarnings.Visibility = report.Warnings.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        Visibility health = report.Health is null ? Visibility.Collapsed : Visibility.Visible;
        TileScore.Visibility = health;
        TileCoverage.Visibility = health;
        if (report.Health is not null)
        {
            TxtResultScoreValue.Text = $"{report.Health.OverallScore} / 100 · {report.Health.ScoreBandLabel}";
            TxtResultCoverageValue.Text = report.Health.DataCoverageSummary;
        }
    }

    private static string DescribeWarning(CollectionWarning warning) => $"{warning.FieldName}: {warning.Reason}";

    /// <summary>One line of the file list on the result screen.</summary>
    private sealed record ResultFile(string Format, string FileName, string Path, string OpenLabel, string AccessibleName);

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

    private void OnOpenReport(object sender, RoutedEventArgs e) =>
        TryOpenFile(File.Exists(_lastReport?.Files.PdfPath) ? _lastReport?.Files.PdfPath : _lastReport?.Files.HtmlPath);

    private void OnOpenResultFile(object sender, RoutedEventArgs e) => TryOpenFile((sender as Button)?.Tag as string);

    private void OnResultWarningsToggled(object sender, RoutedEventArgs e) =>
        PanelResultWarnings.Visibility = TglResultWarnings.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

    private void OnCreateHandover(object sender, RoutedEventArgs e)
    {
        if (_loc is null || _lastReport is null) return;
        string? reason = HandoverFormRules.BlockReason(_lastReport, File.Exists(_lastReport.Files.JsonPath));
        if (reason is not null)
        {
            AppDialog.Inform(this, _loc, _loc.Get("result.createHandover"), _loc.Get(reason));
            return;
        }

        new HandoverFormWindow(_loc, _prefs ?? UserPreferences.Load(), _lastReport, _outputDirectory)
        {
            Owner = Window.GetWindow(this),
        }.ShowDialog();
    }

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
            ShellLauncher.Open(dir);
        }
    }

    private static void TryOpenFile(string? path)
    {
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path)) ShellLauncher.Open(path);
    }

    private void ShowPanel(UIElement panel)
    {
        PanelHome.Visibility = panel == PanelHome ? Visibility.Visible : Visibility.Collapsed;
        PanelProgress.Visibility = panel == PanelProgress ? Visibility.Visible : Visibility.Collapsed;
        PanelResult.Visibility = panel == PanelResult ? Visibility.Visible : Visibility.Collapsed;
    }
}
