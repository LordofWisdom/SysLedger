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

        // The list of contents needs room of its own; without it the choices still explain themselves
        bool wide = w >= 820;
        PanelContents.Visibility = wide ? Visibility.Visible : Visibility.Collapsed;
        ColContents.Width = wide ? new GridLength(2, GridUnitType.Star) : new GridLength(0);

        GridOptions.Columns = w >= 560 ? 2 : 1;

        // Responsive output path max width
        TxtOutputPath.MaxWidth = Math.Max(180, Math.Min(680, w - 420));

        // Handover drawer: 4 fields per row on wide windows, 2 per row on half-screen / narrow windows
        int handoverCols = w >= 820 ? 4 : 2;
        if (GridHandoverFields.Columns != handoverCols)
        {
            GridHandoverFields.Columns = handoverCols;
        }
    }

    /// <summary>Most people come back for the report they just made, so the home screen leads straight to it.</summary>
    public void ShowLatest(ReportArchiveEntry? entry)
    {
        _latestEntry = entry;
        PanelLatest.Visibility = entry is null ? Visibility.Collapsed : Visibility.Visible;
        if (entry is null || _loc is null) return;
        TxtLatestLabel.Text = $"{_loc.Get("home.latest")} · {entry.CreatedAt.ToLocalTime().ToString("g", CultureInfo.GetCultureInfo(_loc.LanguageCode))}";
        TxtLatestName.Text = entry.DisplayName;
        BtnShowLatest.Content = _loc.Get("home.latestShow");
        BtnShareLatest.Content = _loc.Get("share.open");
    }

    private void OnShowLatest(object sender, RoutedEventArgs e) => OpenReportInCenterRequested?.Invoke(_latestEntry?.Id);

    private void OnShareLatest(object sender, RoutedEventArgs e) => Share(_latestEntry);

    private void OnQuickOpenFolder(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_outputDirectory)) return;
        try
        {
            if (!Directory.Exists(_outputDirectory)) Directory.CreateDirectory(_outputDirectory);
            ShellLauncher.OpenFolder(this, _loc!, _outputDirectory);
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
        TxtPrivilegeBadge.Text = _loc.Get("home.privilege.adminShort");
        PanelPrivilege.ToolTip = _loc.Get("home.privilege.adminTip");
        PanelPrivilege.Visibility = _isAdmin ? Visibility.Visible : Visibility.Collapsed;
        TglAdministrator.Visibility = _isAdmin ? Visibility.Collapsed : Visibility.Visible;
        TglAdministrator.ToolTip = _loc.Get("home.admin.tip");
        TxtOutputLabel.Text = _loc.Get("home.outputPathLabel");
        TxtOutputPath.Text = _outputDirectory;
        TxtOutputPath.ToolTip = _outputDirectory;
        BtnQuickOpenFolder.Content = _loc.Get("settings.openFolder");
        BtnQuickChangeFolder.Content = _loc.Get("home.changeFolder");
        UpdateArchiveHealthIndicator();

        TxtOnePageTitle.Text = _loc.Get("home.choice.onePage");
        TxtOnePageDesc.Text = _loc.Get("mode.onePage.desc");
        TxtStandardTitle.Text = _loc.Get("home.choice.standard");
        TxtStandardBadge.Text = _loc.Get("home.choice.recommended");
        TxtStandardDesc.Text = _loc.Get("mode.standard.desc");
        TxtAdvancedTitle.Text = _loc.Get("home.choice.advanced");
        TxtAdvancedDesc.Text = _loc.Get("mode.advanced.desc");
        foreach ((RadioButton choice, TextBlock title, TextBlock text) in new[] { (RdoOnePage, TxtOnePageTitle, TxtOnePageDesc), (RdoStandard, TxtStandardTitle, TxtStandardDesc), (RdoAdvanced, TxtAdvancedTitle, TxtAdvancedDesc) })
        {
            System.Windows.Automation.AutomationProperties.SetName(choice, title.Text);
            System.Windows.Automation.AutomationProperties.SetHelpText(choice, text.Text);
        }
        TxtContentsTitle.Text = _loc.Get("home.contents");
        BtnStart.Content = _loc.Get("home.start");
        ShowChosenMode();

        TxtProgressTitle.Text = _loc.Get("progress.title");
        TxtWarningsHeading.Text = _loc.Get("progress.warningsTitle");
        BtnCancelRun.Content = _loc.Get("progress.cancel");

        TxtResultTitle.Text = _loc.Get("result.title");
        TxtResultFilesLabel.Text = _loc.Get("result.filesLabel");
        TxtResultScoreLabel.Text = _loc.Get("result.scoreLabel");
        TxtResultCoverageLabel.Text = _loc.Get("health.dataCoverage");
        TxtResultWarningsLabel.Text = _loc.Get("result.warningsLabel");
        TxtResultWarningsHint.Text = _loc.Get("result.warningsHint");
        NameFoldButtons();
        BtnOpenReport.Content = _loc.Get("result.openReport");
        BtnShareReport.Content = _loc.Get("share.open");
        System.Windows.Automation.AutomationProperties.SetName(TglResultFiles, _loc.Get("result.filesLabel"));
        TxtAdminNote.Text = _loc.Get("result.adminNote");
        BtnRetryAsAdmin.Content = _loc.Get("result.adminRetry");
        BtnViewInCenter.Content = _loc.Get("result.viewInCenter");
        BtnCreateHandover.Content = _loc.Get("result.createHandover");
        BtnOpenFolder.Content = _loc.Get("result.openFolder");
        BtnCopyFolderPath.Content = _loc.Get("result.copyPath");
        BtnNewReport.Content = _loc.Get("result.newReport");
        TxtQuickOptionsLabel.Text = _loc.Get("home.optionsLabel");
        System.Windows.Automation.AutomationProperties.SetName(TglOptions, _loc.Get("home.optionsLabel"));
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
            TglIncludeSoftware.IsChecked = _prefs.IncludeSoftwareNow;
            TglMaskSensitive.IsChecked = _prefs.MaskNow;
            TglIncludeDocx.IsChecked = _prefs.IncludeDocxNow;
            TglAdministrator.IsChecked = _prefs.ReadAsAdministrator;
        }
        finally
        {
            _syncingOptionToggles = false;
        }
        ShowOptionState(TglIncludeSoftware, "home.toggle.software");
        ShowOptionState(TglMaskSensitive, "home.toggle.masked");
        ShowOptionState(TglIncludeDocx, "home.toggle.docx");
        ShowOptionState(TglAdministrator, "home.admin.label");

        // What is on stays visible while the options are folded away
        var on = new List<string>();
        if (_prefs.IncludeSoftwareNow) on.Add(_loc!.Get("home.toggle.software"));
        if (_prefs.MaskNow) on.Add(_loc!.Get("home.toggle.masked"));
        if (_prefs.IncludeDocxNow) on.Add(_loc!.Get("home.toggle.docx"));
        if (TglHandoverDetails.IsChecked == true) on.Add(_loc!.Get("home.toggle.handover"));
        TxtOptionsSummary.Text = on.Count == 0 ? _loc!.Get("home.optionsNone") : _loc!.Format("home.optionsOn", string.Join(", ", on));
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
        _prefs.IncludeSoftwareNow = TglIncludeSoftware.IsChecked == true;
        _prefs.MaskNow = TglMaskSensitive.IsChecked == true;
        _prefs.IncludeDocxNow = TglIncludeDocx.IsChecked == true;
        _prefs.ReadAsAdministrator = TglAdministrator.IsChecked == true;
        _prefs.Save();
        RefreshActiveOptionBadges();
    }

    private void OnHandoverToggleChanged(object sender, RoutedEventArgs e)
    {
        PanelHandoverDrawer.Visibility = TglHandoverDetails.IsChecked == true
            ? Visibility.Visible
            : Visibility.Collapsed;
        RefreshActiveOptionBadges();
    }

    private void OnOptionsToggled(object sender, RoutedEventArgs e)
    {
        PanelOptions.Visibility = TglOptions.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        NameFoldButtons();
    }

    /// <summary>A button that folds something out says so, and says Hide while it is open.</summary>
    private void NameFoldButtons()
    {
        if (_loc is null) return;
        TglOptions.Content = _loc.Get(TglOptions.IsChecked == true ? "result.warningsHide" : "home.optionsShow");
        TglResultFiles.Content = _loc.Get(TglResultFiles.IsChecked == true ? "result.warningsHide" : "result.warningsShow");
        TglResultWarnings.Content = _loc.Get(TglResultWarnings.IsChecked == true ? "result.warningsHide" : "result.warningsShow");
    }

    private ReportMode ChosenMode => RdoOnePage.IsChecked == true ? ReportMode.OnePageSummary
        : RdoAdvanced.IsChecked == true ? ReportMode.Advanced
        : ReportMode.Standard;

    private void OnModeChosen(object sender, RoutedEventArgs e)
    {
        if (_prefs is null || _loc is null || _syncingOptionToggles) return;
        _prefs.LastReportMode = ChosenMode.ToString();
        _prefs.Save();
        ShowContents();
    }

    /// <summary>The report chosen the last time, or the standard report.</summary>
    private void ShowChosenMode()
    {
        _syncingOptionToggles = true;
        RadioButton choice = _prefs?.LastReportMode switch
        {
            nameof(ReportMode.OnePageSummary) => RdoOnePage,
            nameof(ReportMode.Advanced) => RdoAdvanced,
            _ => RdoStandard,
        };
        choice.IsChecked = true;
        _syncingOptionToggles = false;
        ShowContents();
    }

    private void ShowContents() => ListContents.ItemsSource = ParseBullets(_loc!.Get(ChosenMode switch
    {
        ReportMode.OnePageSummary => "mode.onePage.bullets",
        ReportMode.Advanced => "mode.advanced.bullets",
        _ => "mode.standard.bullets",
    }));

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

    public async Task ExecuteReportAsync(ReportMode mode, bool asAdministrator)
    {
        if (_isRunning || _loc is null || _prefs is null) return;

        // Fail fast if destination folder is inaccessible/read-only before Windows asks for a password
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

        bool includeSoftware = _prefs.IncludeSoftwareNow;
        bool includeDocx = _prefs.IncludeDocxNow;
        bool maskSensitive = _prefs.MaskNow;
        bool enableNetProbe = _prefs.NetworkProbeNow;

        if (asAdministrator && !_isAdmin)
        {
            // Names never go on a command line (other users could see them), so the elevated window starts without them.
            if (BuildHandoverMetadata() is not null &&
                !AppDialog.Confirm(this, _loc, _loc.Get("home.admin.label"), _loc.Get("uac.handoverNote"), _loc.Get("uac.elevate")))
            {
                return;
            }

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
        TglResultFiles.IsChecked = false;
        FillResult(report);
        ShowPanel(PanelResult);
        BtnOpenReport.Focus();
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
        TxtResultFormats.Text = string.Join(", ", files.Select(f => f.Format));
        PanelAdminNote.Visibility = report.IsAdministrator ? Visibility.Collapsed : Visibility.Visible;

        bool pdfMissing = files.All(f => f.Format != "PDF") && !string.IsNullOrWhiteSpace(report.Files.PdfSkippedReason);
        PdfSkippedBanner.Visibility = pdfMissing ? Visibility.Visible : Visibility.Collapsed;
        TxtPdfSkippedNotice.Text = pdfMissing ? report.Files.PdfSkippedReason : string.Empty;

        TxtResultWarningsCount.Text = report.Warnings.Count.ToString(CultureInfo.InvariantCulture);
        ListResultWarnings.ItemsSource = report.Warnings.Select(DescribeWarning).ToList();
        TileWarnings.Visibility = report.Warnings.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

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
    private async void OnStart(object sender, RoutedEventArgs e) => await ExecuteReportAsync(ChosenMode, asAdministrator: _prefs?.ReadAsAdministrator == true);

    private async void OnRetryAsAdmin(object sender, RoutedEventArgs e)
    {
        if (_lastReport is not null) await ExecuteReportAsync(_lastReport.Mode, asAdministrator: true);
    }

    private void OnShareReport(object sender, RoutedEventArgs e)
    {
        if (_lastReport is null) return;
        ReportOutputFiles files = _lastReport.Files;
        // The list has the name a person may have given the report; right after a run it can still be empty
        Share(_latestEntry?.Id == files.ReportId ? _latestEntry : new ReportArchiveEntry
        {
            Id = files.ReportId,
            DisplayName = files.BaseFileName,
            PdfPath = files.PdfPath,
            HtmlPath = files.HtmlPath,
            JsonPath = files.JsonPath,
        });
    }

    private void Share(ReportArchiveEntry? entry)
    {
        if (_loc is not null) ShareReportWindow.ShowFor(this, _loc, entry, _outputDirectory);
    }

    private void OnResultFilesToggled(object sender, RoutedEventArgs e)
    {
        PanelResultFiles.Visibility = TglResultFiles.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        NameFoldButtons();
    }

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

    private void OnResultWarningsToggled(object sender, RoutedEventArgs e)
    {
        PanelResultWarnings.Visibility = TglResultWarnings.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        NameFoldButtons();
    }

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
        BtnStart.Focus();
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
            ShellLauncher.OpenFolder(this, _loc!, dir);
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
