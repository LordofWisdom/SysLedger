using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.DataCollection;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;
using Microsoft.Win32;

namespace ITDeviceReporting.App;

public partial class SettingsWindow : Window
{
    private readonly ILocalizer _loc;
    private readonly FullDeviceReport? _lastReport;
    private string? _lastExportedZipPath;
    private bool _isExportingDiag;
    public string SelectedOutputDirectory { get; private set; }

    /// <summary>
    /// The person chose a folder. The one shown at first may only stand in for a saved one on a server that is out of reach.
    /// </summary>
    public bool FolderWasChosen { get; private set; }
    public AppTheme SelectedTheme { get; private set; }
    public bool IncludeDocx { get; private set; }
    public bool IncludeInstalledSoftware { get; private set; }
    public bool MaskSensitiveData { get; private set; }
    public bool CheckUpdatesOnStartup { get; private set; }
    public bool EnableNetworkProbe { get; private set; }
    public bool DeveloperModeEnabled { get; private set; }
    public bool VerboseDiagnosticLogging { get; private set; }

    public SettingsWindow(
        ILocalizer localizer,
        string currentOutputDirectory,
        AppTheme currentTheme,
        bool includeDocx,
        bool includeInstalledSoftware,
        bool maskSensitiveData = false,
        bool checkUpdatesOnStartup = true,
        bool enableNetworkProbe = false,
        bool developerModeEnabled = false,
        bool verboseDiagnosticLogging = false,
        FullDeviceReport? lastReport = null)
    {
        _loc = localizer;
        _lastReport = lastReport;
        SelectedOutputDirectory = currentOutputDirectory;
        SelectedTheme = currentTheme;
        IncludeDocx = includeDocx;
        IncludeInstalledSoftware = includeInstalledSoftware;
        MaskSensitiveData = maskSensitiveData;
        CheckUpdatesOnStartup = checkUpdatesOnStartup;
        EnableNetworkProbe = enableNetworkProbe;
        DeveloperModeEnabled = developerModeEnabled;
        VerboseDiagnosticLogging = verboseDiagnosticLogging;

        InitializeComponent();
        Rect workArea = SystemParameters.WorkArea;
        if (workArea.Height > 0 && Height > workArea.Height - 24) Height = Math.Max(MinHeight, workArea.Height - 24);
        ThemeManager.AttachTitleBarTheme(this);

        Title = _loc.Get("settings.title");
        TxtHeaderTitle.Text = _loc.Get("settings.title");
        TxtHeaderSubtitle.Text = _loc.Get("settings.subtitle");

        TxtOutputLabel.Text = _loc.Get("settings.outputFolder");
        TxtOutputHint.Text = _loc.Get("settings.outputHint");
        BtnBrowse.Content = _loc.Get("settings.browse");
        BtnOpenCurrentFolder.Content = _loc.Get("settings.openFolder");
        BtnResetDefault.Content = _loc.Get("settings.resetDefault");

        TxtAppearanceSection.Text = _loc.Get("settings.appearanceSection");
        TxtLangLabel.Text = _loc.Get("settings.language");
        TxtThemeLabel.Text = _loc.Get("settings.themeShort");
        TxtThemePrintNote.Text = _loc.Get("settings.themePrintNote");
        CmbThemeLight.Content = _loc.Get("theme.light");
        CmbThemeDark.Content = _loc.Get("theme.dark");

        TxtOptionsLabel.Text = _loc.Get("settings.options");
        TxtSwTitle.Text = _loc.Get("settings.softwareTitle");
        TxtSwDesc.Text = _loc.Get("settings.includeSoftware");
        TxtMaskTitle.Text = _loc.Get("settings.maskTitle");
        TxtMaskDesc.Text = _loc.Get("settings.maskSensitive");
        TxtDocxTitle.Text = _loc.Get("settings.docxTitle");
        TxtDocxDesc.Text = _loc.Get("settings.includeDocx");

        TxtUpdateSection.Text = _loc.Get("settings.updateSection");
        TxtUpdateTitle.Text = _loc.Get("settings.checkUpdatesTitle");
        TxtUpdateDesc.Text = _loc.Get("settings.checkUpdatesDesc");
        TxtNetProbeTitle.Text = _loc.Get("settings.netProbeTitle");
        TxtNetProbeDesc.Text = _loc.Get("settings.netProbeDesc");

        TxtDevSection.Text = _loc.Get("settings.devSection");
        TxtDevModeTitle.Text = _loc.Get("settings.devModeTitle");
        TxtDevModeDesc.Text = _loc.Get("settings.devModeDesc");
        TxtVerboseLogTitle.Text = _loc.Get("settings.devVerboseTitle");
        TxtVerboseLogDesc.Text = _loc.Get("settings.devVerboseDesc");
        TxtDiagExportTitle.Text = _loc.Get("settings.devExportTitle");
        TxtDiagExportDesc.Text = _loc.Get("settings.devExportDesc");
        TxtDiagRedactLabel.Text = _loc.Get("settings.devRedactLabel");
        TxtDiagContentsLabel.Text = _loc.Get("settings.devContentsLabel");
        TxtDiagContentsList.Text = string.Join("\n", DiagnosticPackageService.GetPackagePreviewContents().Select(p => "• " + p));
        BtnExportDiagnostics.Content = _loc.Get("settings.devExportBtn");
        BtnOpenLogsFolder.Content = _loc.Get("settings.devOpenLogsBtn");
        BtnOpenExportedZipFolder.Content = _loc.Get("settings.openFolder");

        BtnSave.Content = _loc.Get("settings.save");
        BtnClose.Content = _loc.Get("dialog.cancel");

        TxtFolder.Text = currentOutputDirectory;
        TxtFolder.ToolTip = currentOutputDirectory;
        FolderWasChosen = false;
        CmbLanguage.SelectedIndex = _loc.LanguageCode == JsonLocalizer.EnglishCode ? 1 : 0;
        CmbTheme.SelectedIndex = currentTheme == AppTheme.Dark ? 1 : 0;
        ChkIncludeDocx.IsChecked = includeDocx;
        ChkIncludeSoftware.IsChecked = includeInstalledSoftware;
        ChkMaskSensitive.IsChecked = maskSensitiveData;
        ChkCheckUpdates.IsChecked = checkUpdatesOnStartup;
        ChkEnableNetworkProbe.IsChecked = enableNetworkProbe;
        ChkDeveloperMode.IsChecked = developerModeEnabled;
        ChkVerboseLogging.IsChecked = verboseDiagnosticLogging;
        PanelDeveloperTools.Visibility = developerModeEnabled ? Visibility.Visible : Visibility.Collapsed;

        RefreshFolderStatusBadge();
    }

    private void OnFolderTextChanged(object sender, TextChangedEventArgs e)
    {
        FolderWasChosen = true;
        TxtFolder.ToolTip = TxtFolder.Text;
        PanelFolderFeedback.Visibility = Visibility.Collapsed;
        RefreshFolderStatusBadge();
    }

    private void RefreshFolderStatusBadge()
    {
        string raw = (TxtFolder.Text ?? string.Empty).Trim();
        bool hasUnsafePathChars = raw.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ||
                                  raw.IndexOfAny(['*', '?', '<', '>', '|', '"']) >= 0;
        bool hasTraversalSegment = raw.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries)
            .Any(seg => seg.Equals("..", StringComparison.Ordinal));

        if (string.IsNullOrWhiteSpace(raw) || hasUnsafePathChars || hasTraversalSegment)
        {
            SetFolderBadge("BadgeRedBgBrush", "BadgeRedFgBrush", _loc.Get("settings.folderStatus.invalid"));
            BtnOpenCurrentFolder.IsEnabled = false;
            return;
        }

        // Avoid blocking UI thread with synchronous SMB timeouts while typing incomplete UNC paths (\\server\share)
        if (raw.StartsWith(@"\\", StringComparison.Ordinal))
        {
            SetFolderBadge("BadgeAmberBgBrush", "BadgeAmberFgBrush", _loc.Get("settings.folderStatus.willCreate"));
            BtnOpenCurrentFolder.IsEnabled = false;
            return;
        }

        try
        {
            string full = Path.GetFullPath(raw);
            if (NetworkFolder.Exists(full))
            {
                SetFolderBadge("BadgeGreenBgBrush", "BadgeGreenFgBrush", _loc.Get("settings.folderStatus.ready"));
                BtnOpenCurrentFolder.IsEnabled = true;
            }
            else
            {
                string? root = Path.GetPathRoot(full);
                if (!string.IsNullOrWhiteSpace(root) && NetworkFolder.Exists(root))
                {
                    SetFolderBadge("BadgeAmberBgBrush", "BadgeAmberFgBrush", _loc.Get("settings.folderStatus.willCreate"));
                    BtnOpenCurrentFolder.IsEnabled = false;
                }
                else
                {
                    SetFolderBadge("BadgeRedBgBrush", "BadgeRedFgBrush", _loc.Get("settings.folderStatus.invalid"));
                    BtnOpenCurrentFolder.IsEnabled = false;
                }
            }
        }
        catch
        {
            SetFolderBadge("BadgeRedBgBrush", "BadgeRedFgBrush", _loc.Get("settings.folderStatus.invalid"));
            BtnOpenCurrentFolder.IsEnabled = false;
        }
    }

    private void SetFolderBadge(string bgKey, string fgKey, string text)
    {
        if (TryFindResource(bgKey) is Brush bg) BadgeFolderStatus.Background = bg;
        if (TryFindResource(fgKey) is Brush fg)
        {
            DotFolderStatus.Fill = fg;
            TxtFolderStatus.Foreground = fg;
        }
        TxtFolderStatus.Text = text;
    }

    private void ShowInlineFeedback(string message, bool isError)
    {
        string bgKey = isError ? "BadgeRedBgBrush" : "BadgeGreenBgBrush";
        string fgKey = isError ? "BadgeRedFgBrush" : "BadgeGreenFgBrush";
        if (TryFindResource(bgKey) is Brush bg) PanelFolderFeedback.Background = bg;
        if (TryFindResource(fgKey) is Brush fg) TxtFolderFeedback.Foreground = fg;
        TxtFolderFeedback.Text = message;
        PanelFolderFeedback.Visibility = Visibility.Visible;
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = _loc.Get("settings.outputFolder"),
            InitialDirectory = NetworkFolder.Exists(TxtFolder.Text) ? TxtFolder.Text : ElevationHelper.ResolveDefaultReportsDirectory()
        };

        if (dialog.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
        {
            TxtFolder.Text = dialog.FolderName;
            ShowInlineFeedback(_loc.Get("settings.folderUpdated"), isError: false);
        }
    }

    private void OnOpenCurrentFolder(object sender, RoutedEventArgs e)
    {
        string path = (TxtFolder.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(path) || !NetworkFolder.Exists(path))
        {
            ShowInlineFeedback(_loc.Get("settings.invalidPath"), isError: true);
            return;
        }

        if (!ShellLauncher.Open(path)) ShowInlineFeedback(_loc.Get("settings.invalidPath"), isError: true);
    }

    private void OnResetDefault(object sender, RoutedEventArgs e)
    {
        TxtFolder.Text = ElevationHelper.ResolveDefaultReportsDirectory();
        FolderWasChosen = true;
        ShowInlineFeedback(_loc.Get("settings.folderResetSuccess"), isError: false);
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        try
        {
            SelectedOutputDirectory = NetworkFolder.Validate(TxtFolder.Text);
            if (CmbLanguage.SelectedItem is ComboBoxItem item && item.Tag is string langCode)
            {
                _loc.SetLanguage(langCode);
            }

            if (CmbTheme.SelectedItem is ComboBoxItem themeItem && themeItem.Tag is string themeTag)
            {
                SelectedTheme = ThemeManager.Parse(themeTag);
            }

            IncludeDocx = ChkIncludeDocx.IsChecked == true;
            IncludeInstalledSoftware = ChkIncludeSoftware.IsChecked == true;
            MaskSensitiveData = ChkMaskSensitive.IsChecked == true;
            CheckUpdatesOnStartup = ChkCheckUpdates.IsChecked == true;
            EnableNetworkProbe = ChkEnableNetworkProbe.IsChecked == true;
            DeveloperModeEnabled = ChkDeveloperMode.IsChecked == true;
            VerboseDiagnosticLogging = ChkVerboseLogging.IsChecked == true;

            DialogResult = true;
            Close();
        }
        catch
        {
            ShowInlineFeedback(_loc.Get("settings.invalidPath"), isError: true);
        }
    }

    private void OnDeveloperModeToggled(object sender, RoutedEventArgs e)
    {
        if (PanelDeveloperTools is not null)
        {
            PanelDeveloperTools.Visibility = ChkDeveloperMode.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private async void OnExportDiagnostics(object sender, RoutedEventArgs e)
    {
        if (_isExportingDiag) return;

        bool redact = ChkDiagRedact.IsChecked == true;
        if (!redact)
        {
            if (!AppDialog.Confirm(
                    this,
                    _loc,
                    _loc.Get("settings.devUnredactedWarnTitle"),
                    _loc.Get("settings.devUnredactedWarnMsg"),
                    _loc.Get("settings.devUnredactedConfirm"),
                    DialogKind.Warning))
            {
                return;
            }
        }

        string exportDir;
        try
        {
            string baseDir = NetworkFolder.Validate(TxtFolder.Text);
            exportDir = Path.Combine(baseDir, "Diagnostics");
            Directory.CreateDirectory(exportDir);
        }
        catch
        {
            ShowDiagFeedback(_loc.Get("settings.invalidPath"), isError: true);
            return;
        }

        _isExportingDiag = true;
        BtnExportDiagnostics.IsEnabled = false;
        BtnExportDiagnostics.Content = _loc.Get("settings.devExportRunning");
        BtnOpenExportedZipFolder.Visibility = Visibility.Collapsed;
        PanelDiagFeedback.Visibility = Visibility.Collapsed;

        bool devMode = ChkDeveloperMode.IsChecked == true;
        bool verbose = ChkVerboseLogging.IsChecked == true;
        bool includeSw = ChkIncludeSoftware.IsChecked == true;
        bool isAdmin = ElevationHelper.IsAdministrator();
        string lang = _loc.LanguageCode;

        var configSummary = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["languageCode"] = lang,
            ["theme"] = (CmbTheme.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? SelectedTheme.ToString(),
            ["includeInstalledSoftware"] = includeSw,
            ["includeDocx"] = ChkIncludeDocx.IsChecked == true,
            ["maskSensitiveData"] = ChkMaskSensitive.IsChecked == true,
            ["checkUpdatesOnStartup"] = ChkCheckUpdates.IsChecked == true,
            ["enableNetworkProbe"] = ChkEnableNetworkProbe.IsChecked == true,
            ["developerModeEnabled"] = devMode,
            ["verboseDiagnosticLogging"] = verbose
        };

        try
        {
            DiagnosticExportResult result = await Task.Run(async () =>
            {
                var sw = Stopwatch.StartNew();
                FullDeviceReport? report = _lastReport;
                if (report is null)
                {
                    var wmi = new WmiClient(App.Logger);
                    try
                    {
                        var collector = new WindowsCoreInventoryCollector(wmi);
                        var warnings = new List<CollectionWarning>();
                        var opts = new ReportOptions
                        {
                            Mode = ReportMode.Standard,
                            LanguageCode = lang,
                            OutputDirectory = exportDir,
                            IsAdministrator = isAdmin,
                            TargetUser = ElevationHelper.GetCurrentUserDisplay(),
                            ComputerName = Environment.MachineName,
                            IncludeInstalledSoftware = includeSw,
                            MaskSensitiveData = false
                        };
                        CoreInventoryData core = await collector.CollectAsync(opts, _loc, warnings, CancellationToken.None).ConfigureAwait(false);
                        report = new FullDeviceReport
                        {
                            AppVersion = ITDeviceReporting.Core.AppInfo.Version,
                            Mode = ReportMode.Standard,
                            LanguageCode = lang,
                            GeneratedAt = DateTimeOffset.Now,
                            IsAdministrator = isAdmin,
                            SoftwareScanEnabled = includeSw,
                            ComputerName = core.ComputerName,
                            TargetUser = core.ActiveUser,
                            Core = core,
                            Warnings = warnings
                        };
                    }
                    finally
                    {
                        wmi.ClearCache();
                    }
                }

                sw.Stop();
                App.Logger.RecordMetric("DiagnosticCollection", sw.ElapsedMilliseconds, succeeded: true);

                var archiveSvc = new ReportArchiveService(App.Logger);
                List<ReportGenerationStatusRecord> recentStatuses = archiveSvc.LoadIndex(Path.GetDirectoryName(exportDir) ?? exportDir).Reports
                    .Take(10)
                    .Select(entry => new ReportGenerationStatusRecord
                    {
                        ReportId = entry.Id,
                        Mode = entry.Mode.ToString(),
                        GeneratedAt = entry.CreatedAt,
                        HasHtml = !string.IsNullOrWhiteSpace(entry.HtmlPath) && File.Exists(entry.HtmlPath),
                        HasPdf = !string.IsNullOrWhiteSpace(entry.PdfPath) && File.Exists(entry.PdfPath),
                        HasJson = !string.IsNullOrWhiteSpace(entry.JsonPath) && File.Exists(entry.JsonPath),
                        HasCsv = !string.IsNullOrWhiteSpace(entry.CsvPath) && File.Exists(entry.CsvPath),
                        HasDocx = !string.IsNullOrWhiteSpace(entry.DocxPath) && File.Exists(entry.DocxPath)
                    })
                    .ToList();

                var pkgService = new DiagnosticPackageService();
                return pkgService.Export(new DiagnosticExportRequest
                {
                    OutputDirectory = exportDir,
                    AppVersion = ITDeviceReporting.Core.AppInfo.Version,
                    LanguageCode = lang,
                    IsAdministrator = isAdmin,
                    RunsAsOtherAccount = SessionUser.Current.IsOtherAccount,
                    RedactSensitiveData = redact,
                    DeveloperModeEnabled = devMode,
                    VerboseLoggingEnabled = verbose,
                    ConfigurationSummary = configSummary,
                    Report = report,
                    Logger = App.Logger,
                    RecentReportStatuses = recentStatuses
                });
            });

            _lastExportedZipPath = result.ZipFilePath;
            BtnOpenExportedZipFolder.Visibility = Visibility.Visible;
            ShowDiagFeedback(
                _loc.Format("settings.devExportSuccess", Path.GetFileName(result.ZipFilePath), result.FileCount),
                isError: false);
        }
        catch (Exception ex)
        {
            App.Logger.Error("DiagnosticExport", "Failed to export diagnostic ZIP package.", ex, eventId: "DIAG_EXPORT_ERR");
            ShowDiagFeedback(_loc.Get("settings.devExportFailed"), isError: true);
        }
        finally
        {
            _isExportingDiag = false;
            BtnExportDiagnostics.IsEnabled = true;
            BtnExportDiagnostics.Content = _loc.Get("settings.devExportBtn");
        }
    }

    private void OnOpenLogsFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            string logDir = App.Logger.LogDirectory;
            if (!Directory.Exists(logDir)) Directory.CreateDirectory(logDir);
            if (ElevationHelper.IsHiddenFromSessionUser(logDir))
            {
                // The log lies in the profile of the administrator; the person at the computer gets a copy
                string copies = Path.Combine(NetworkFolder.Validate(TxtFolder.Text), "Diagnostics", "Logs");
                Directory.CreateDirectory(copies);
                foreach (string log in Directory.EnumerateFiles(logDir)) File.Copy(log, PathSecurity.SafeCombine(copies, Path.GetFileName(log)), overwrite: true);
                logDir = copies;
            }

            ShellLauncher.Open(logDir);
        }
        catch
        {
            ShowDiagFeedback(_loc.Get("settings.invalidPath"), isError: true);
        }
    }

    private void OnOpenExportedZipFolder(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_lastExportedZipPath)) return;
        if (File.Exists(_lastExportedZipPath))
        {
            ShellLauncher.ShowInFolder(_lastExportedZipPath);
            return;
        }

        string? dir = Path.GetDirectoryName(_lastExportedZipPath);
        if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir)) ShellLauncher.Open(dir);
    }

    private void ShowDiagFeedback(string message, bool isError)
    {
        string bgKey = isError ? "BadgeRedBgBrush" : "BadgeGreenBgBrush";
        string fgKey = isError ? "BadgeRedFgBrush" : "BadgeGreenFgBrush";
        if (TryFindResource(bgKey) is Brush bg) PanelDiagFeedback.Background = bg;
        if (TryFindResource(fgKey) is Brush fg) TxtDiagFeedback.Foreground = fg;
        TxtDiagFeedback.Text = message;
        PanelDiagFeedback.Visibility = Visibility.Visible;
    }

    private void OnClose(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
