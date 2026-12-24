using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.DataCollection;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.App;

public partial class MainWindow : Window, IDisposable
{
    private static readonly Geometry MoonIcon = Geometry.Parse("M12,3a9,9 0 1,0 9,9a7,7 0 0,1 -9,-9Z");
    private static readonly Geometry SunIcon = Geometry.Parse("M12,7a5,5 0 1,0 5,5A5,5 0 0,0 12,7ZM12,1V4M12,20V23M4.22,4.22L6.34,6.34M17.66,17.66L19.78,19.78M1,12H4M20,12H23M4.22,19.78L6.34,17.66M17.66,6.34L19.78,4.22");

    private static readonly string CurrentAppVersion = ITDeviceReporting.Core.AppInfo.Version;

    private readonly ILocalizer _loc;
    private readonly UserPreferences _prefs;
    private readonly UpdateCheckService _updateChecker = new();
    private readonly CancellationTokenSource _updateCts = new();
    private readonly ReportMode? _autoRunMode;
    private readonly bool? _cliIncludeSoftware;
    private readonly bool? _cliIncludeDocx;
    private readonly bool? _cliMaskSensitive;
    private readonly bool? _cliEnableNetworkProbe;
    private UpdateCheckResult? _availableUpdate;
    private string _outputDirectory;
    private bool _isReportCenterActive;
    private bool _disposed;

    public MainWindow(
        ILocalizer localizer,
        string outputDirectory,
        UserPreferences preferences,
        ReportMode? autoRunMode = null,
        bool? cliIncludeSoftware = null,
        bool? cliIncludeDocx = null,
        bool? cliMaskSensitive = null,
        bool? cliEnableNetworkProbe = null)
    {
        _loc = localizer;
        _prefs = preferences;
        _outputDirectory = outputDirectory;
        _autoRunMode = autoRunMode;
        _cliIncludeSoftware = cliIncludeSoftware;
        _cliIncludeDocx = cliIncludeDocx;
        _cliMaskSensitive = cliMaskSensitive;
        _cliEnableNetworkProbe = cliEnableNetworkProbe;

        bool isAdmin = ElevationHelper.IsAdministrator();

        InitializeComponent();
        Rect workArea = SystemParameters.WorkArea;
        if (workArea.Height > 0 && Height > workArea.Height - 24) Height = Math.Max(MinHeight, workArea.Height - 24);
        if (workArea.Width > 0 && Width > workArea.Width - 24) Width = Math.Max(MinWidth, workArea.Width - 24);
        ThemeManager.AttachTitleBarTheme(this);

        GenerateView.Initialize(_loc, _prefs, _outputDirectory, isAdmin);
        ReportCenterViewControl.Initialize(_loc, _outputDirectory, _prefs);

        GenerateView.OpenSettingsRequested += () => OnOpenSettings(this, new RoutedEventArgs());
        GenerateView.RunningStateChanged += OnRunningStateChanged;
        GenerateView.ReportGenerated += report => ReportCenterViewControl.RefreshArchiveList(report.Files.ReportId);
        GenerateView.OpenReportInCenterRequested += async id =>
        {
            try { await OpenReportCenterAsync(id); }
            catch (Exception ex) { App.Logger.Error("MainWindow", "Failed switching to Report Center.", ex); }
        };
        GenerateView.RequestHostWindowClose += Close;
        ReportCenterViewControl.ArchiveCountChanged += _ => UpdateNavTabLabels();
        ReportCenterViewControl.ReportsDeleted += ids => GenerateView.OnArchivedReportsDeleted(ids);
        ReportCenterViewControl.NewReportRequested += SwitchToGenerateHome;

        ApplyLocalization();
        UpdateActiveTabStyles();
        UpdateResponsiveHeader(Width);

        ThemeManager.ThemeChanged += OnThemeChanged;

        Closing += (_, _) =>
        {
            if (!_disposed)
            {
                try { _updateCts.Cancel(); } catch { /* ignore */ }
            }
            GenerateView.CancelIfRunning(isHostClosing: true);
        };
        Closed += (_, _) =>
        {
            ThemeManager.ThemeChanged -= OnThemeChanged;
            Dispose();
        };

        Loaded += async (_, _) =>
        {
            try
            {
                if (_prefs.CheckUpdatesOnStartup)
                {
                    _ = CheckForUpdatesOnceAsync();
                }

                if (_autoRunMode.HasValue)
                {
                    await GenerateView.ExecuteReportAsync(
                        _autoRunMode.Value,
                        skipUacPrompt: true,
                        _cliIncludeSoftware,
                        _cliIncludeDocx,
                        _cliMaskSensitive,
                        _cliEnableNetworkProbe);
                }
            }
            catch (Exception ex)
            {
                App.Logger.Error("MainWindow", "Loaded handler failed.", ex);
            }
        };
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _updateCts.Cancel(); } catch { /* ignore */ }
        _updateCts.Dispose();
        GenerateView.Dispose();
        ReportCenterViewControl.Dispose();
        GC.SuppressFinalize(this);
    }

    private async Task CheckForUpdatesOnceAsync()
    {
        try
        {
            UpdateCheckResult result = await _updateChecker.CheckOnceAsync(CurrentAppVersion, _updateCts.Token).ConfigureAwait(false);
            if (!result.Succeeded || !result.IsUpdateAvailable) return;

            _availableUpdate = result;
            await Dispatcher.InvokeAsync(() =>
            {
                TxtUpdateBanner.Text = _loc.Format("update.bannerText", result.LatestVersion);
                BtnUpdateDetails.Content = _loc.Get("update.viewDetails");
                UpdateBanner.Visibility = Visibility.Visible;
            });
        }
        catch
        {
            // Never disrupt normal offline operation
        }
    }

    private void OnOpenUpdateDialog(object sender, RoutedEventArgs e)
    {
        if (_availableUpdate is null) return;
        var dlg = new UpdateDialog(_loc, _availableUpdate) { Owner = this };
        dlg.ShowDialog();
    }

    private void OnDismissUpdateBanner(object sender, RoutedEventArgs e)
    {
        UpdateBanner.Visibility = Visibility.Collapsed;
    }

    private void OnRunningStateChanged(bool running)
    {
        BtnToggleLang.IsEnabled = !running;
        BtnSettings.IsEnabled = !running;
        BtnTabReportCenter.IsEnabled = !running;
    }

    private void OnThemeChanged(AppTheme _)
    {
        Dispatcher.Invoke(() =>
        {
            UpdateThemeToggleButton();
            UpdateActiveTabStyles();
            GenerateView.UpdatePrivilegeBrush();
            ReportCenterViewControl.RefreshThemeVisuals();
        });
    }

    private void ApplyLocalization()
    {
        Title = _loc.Get("app.fullTitle");
        TxtAppTitle.Text = _loc.Get("app.name");
        TxtVersion.Text = $"v{CurrentAppVersion}";
        TxtDevBadge.Text = _loc.Get("devStatus.badge");
        TxtSubtitle.Text = _loc.Get("app.subtitle");

        if (_availableUpdate is not null)
        {
            TxtUpdateBanner.Text = _loc.Format("update.bannerText", _availableUpdate.LatestVersion);
            BtnUpdateDetails.Content = _loc.Get("update.viewDetails");
        }

        UpdateThemeToggleButton();
        BtnToggleLang.Content = _loc.LanguageCode == JsonLocalizer.TurkishCode ? "EN" : "TR";
        TxtSettingsBtn.Text = _loc.Get("nav.settings");
        BtnSettings.ToolTip = _loc.Get("nav.settings");
        TxtAboutBtn.Text = _loc.Get("nav.about");
        BtnAbout.ToolTip = _loc.Get("nav.about");

        // On narrow windows the texts beside the icons are hidden; the names stay for screen readers.
        AutomationProperties.SetName(BtnSettings, _loc.Get("nav.settings"));
        AutomationProperties.SetName(BtnAbout, _loc.Get("nav.about"));
        AutomationProperties.SetName(BtnToggleLang, _loc.Get("nav.language"));
        BtnToggleLang.ToolTip = _loc.LanguageCode == JsonLocalizer.TurkishCode ? "English" : "Türkçe";
        UpdateNavTabLabels();

        TxtFooterReadOnly.Text = _loc.Get("common.readOnlyNotice");
        TxtFooterCreatedBy.Text = _loc.Get("about.createdBy");

        GenerateView.ApplyLocalization();
        ReportCenterViewControl.ApplyLocalization();
    }

    private void UpdateThemeToggleButton()
    {
        bool isDark = ThemeManager.CurrentTheme == AppTheme.Dark;
        TxtToggleTheme.Text = isDark ? _loc.Get("theme.light") : _loc.Get("theme.dark");
        IconThemePath.Data = isDark ? SunIcon : MoonIcon;
        IconThemePath.Stroke = isDark ? Brushes.Gold : null;
        IconThemePath.StrokeThickness = isDark ? 1.8 : 0;
        IconThemePath.Fill = isDark ? Brushes.Gold : new SolidColorBrush(Color.FromRgb(226, 232, 240));
        BtnToggleTheme.ToolTip = _loc.Get("theme.toggleTooltip") + " (Ctrl+T)";
        AutomationProperties.SetName(BtnToggleTheme, _loc.Get("theme.toggleTooltip"));
    }

    private void UpdateNavTabLabels()
    {
        TxtTabGenerate.Text = _loc.Get("nav.tab.generate");
        string centerBase = _loc.Get("nav.tab.reportCenter");
        int count = ReportCenterViewControl.ArchiveCount;
        TxtTabReportCenter.Text = count > 0 ? $"{centerBase} ({count})" : centerBase;
        GenerateView.ShowGuide(count == 0);
        GenerateView.ShowLatest(ReportCenterViewControl.LatestEntry);
    }

    private void UpdateActiveTabStyles()
    {
        Brush activeBg = (TryFindResource("HeaderTabActiveBrush") as Brush) ?? Brushes.RoyalBlue;
        Brush transparent = Brushes.Transparent;
        Brush white = Brushes.White;
        Brush muted = new SolidColorBrush(Color.FromRgb(203, 213, 225));

        BtnTabGenerate.Background = _isReportCenterActive ? transparent : activeBg;
        BtnTabGenerate.Foreground = _isReportCenterActive ? muted : white;

        BtnTabReportCenter.Background = _isReportCenterActive ? activeBg : transparent;
        BtnTabReportCenter.Foreground = _isReportCenterActive ? white : muted;
    }

    private void OnToggleTheme(object sender, RoutedEventArgs e)
    {
        AppTheme next = ThemeManager.Toggle();
        _prefs.Theme = next.ToString();
        _prefs.Save();
    }

    private void OnToggleLanguage(object sender, RoutedEventArgs e)
    {
        if (GenerateView.IsRunning) return;
        string next = _loc.LanguageCode == JsonLocalizer.TurkishCode
            ? JsonLocalizer.EnglishCode
            : JsonLocalizer.TurkishCode;
        _loc.SetLanguage(next);
        _prefs.LanguageCode = next;
        _prefs.Save();
        ApplyLocalization();
    }

    private void OnOpenSettings(object sender, RoutedEventArgs e)
    {
        if (GenerateView.IsRunning) return;
        var win = new SettingsWindow(
            _loc,
            _outputDirectory,
            ThemeManager.CurrentTheme,
            _prefs.IncludeDocx,
            _prefs.IncludeInstalledSoftware,
            _prefs.MaskSensitiveData,
            _prefs.CheckUpdatesOnStartup,
            _prefs.EnableNetworkProbe,
            _prefs.DeveloperModeEnabled,
            _prefs.VerboseDiagnosticLogging,
            GenerateView.LastGeneratedReport)
        {
            Owner = this
        };
        if (win.ShowDialog() == true)
        {
            _outputDirectory = win.SelectedOutputDirectory;
            _prefs.OutputDirectory = _outputDirectory;
            _prefs.LanguageCode = _loc.LanguageCode;
            _prefs.Theme = win.SelectedTheme.ToString();
            _prefs.IncludeDocx = win.IncludeDocx;
            _prefs.IncludeInstalledSoftware = win.IncludeInstalledSoftware;
            _prefs.MaskSensitiveData = win.MaskSensitiveData;
            _prefs.CheckUpdatesOnStartup = win.CheckUpdatesOnStartup;
            _prefs.EnableNetworkProbe = win.EnableNetworkProbe;
            _prefs.DeveloperModeEnabled = win.DeveloperModeEnabled;
            _prefs.VerboseDiagnosticLogging = win.VerboseDiagnosticLogging;
            _prefs.Save();
            App.Logger.DebugLoggingEnabled = _prefs.DeveloperModeEnabled && _prefs.VerboseDiagnosticLogging;

            if (win.SelectedTheme != ThemeManager.CurrentTheme)
            {
                ThemeManager.Apply(win.SelectedTheme);
            }

            GenerateView.UpdateOutputDirectory(_outputDirectory);
            GenerateView.RefreshActiveOptionBadges();
            ReportCenterViewControl.UpdateOutputDirectory(_outputDirectory);
            ApplyLocalization();
        }
    }

    private void OnOpenAbout(object sender, RoutedEventArgs e)
    {
        var win = new AboutWindow(_loc) { Owner = this };
        win.ShowDialog();
    }

    private void OnOpenGitHub(object sender, RoutedEventArgs e) =>
        ExternalLinkGuard.TryOpenWhitelistedUrl(ExternalLinkGuard.GitHubProfileUrl);

    private void OnOpenLinkedIn(object sender, RoutedEventArgs e) =>
        ExternalLinkGuard.TryOpenWhitelistedUrl(ExternalLinkGuard.LinkedInProfileUrl);

    private void OnSwitchTabGenerate(object sender, RoutedEventArgs e) => SwitchToGenerateHome();

    private void SwitchToGenerateHome()
    {
        _isReportCenterActive = false;
        GenerateView.Visibility = Visibility.Visible;
        if (!GenerateView.IsRunning)
        {
            GenerateView.ShowHome();
        }
        ReportCenterViewControl.Visibility = Visibility.Collapsed;
        ReportCenterViewControl.SetActive(false);
        UpdateActiveTabStyles();
    }

    private async void OnSwitchTabReportCenter(object sender, RoutedEventArgs e)
    {
        await OpenReportCenterAsync(selectReportId: null);
    }

    public async Task OpenReportCenterAsync(string? selectReportId)
    {
        _isReportCenterActive = true;
        GenerateView.Visibility = Visibility.Collapsed;
        ReportCenterViewControl.Visibility = Visibility.Visible;
        UpdateActiveTabStyles();
        await ReportCenterViewControl.ActivateAndLoadAsync(selectReportId);
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateResponsiveHeader(e.NewSize.Width);
    }

    private void UpdateResponsiveHeader(double width)
    {
        // Prevent any header element overlap across full-screen, half-screen, and compact windows
        bool compactNav = width < 1080;
        bool hideSubtitle = width < 920;
        bool compactUtilityButtons = width < 780;
        bool hideDevBadge = width < 720;

        TxtSubtitle.Visibility = hideSubtitle ? Visibility.Collapsed : Visibility.Visible;
        BadgeDevStatus.Visibility = hideDevBadge ? Visibility.Collapsed : Visibility.Visible;

        Visibility utilTextVis = compactUtilityButtons ? Visibility.Collapsed : Visibility.Visible;
        TxtToggleTheme.Visibility = utilTextVis;
        TxtSettingsBtn.Visibility = utilTextVis;
        TxtAboutBtn.Visibility = utilTextVis;

        if (compactNav)
        {
            if (NavTabsHost.Parent is System.Windows.Controls.Grid parentGrid)
            {
                parentGrid.Children.Remove(NavTabsHost);
                NavTabsHost.Margin = new Thickness(0);
                NavTabsHost.HorizontalAlignment = HorizontalAlignment.Left;
                CompactNavRow.Child = NavTabsHost;
                CompactNavRow.Visibility = Visibility.Visible;
            }
        }
        else
        {
            if (CompactNavRow.Child == NavTabsHost)
            {
                CompactNavRow.Child = null;
                CompactNavRow.Visibility = Visibility.Collapsed;
                if (TxtSubtitle.Parent is FrameworkElement &&
                    CompactNavRow.Parent is System.Windows.Controls.Grid headerOuter &&
                    headerOuter.Children[0] is System.Windows.Controls.Grid topRowGrid)
                {
                    NavTabsHost.Margin = new Thickness(10, 0, 10, 0);
                    NavTabsHost.HorizontalAlignment = HorizontalAlignment.Left;
                    System.Windows.Controls.Grid.SetColumn(NavTabsHost, 1);
                    topRowGrid.Children.Add(NavTabsHost);
                }
            }
        }
    }

    private async void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
        {
            e.Handled = true;
            try
            {
                if (!_isReportCenterActive && !GenerateView.IsRunning)
                {
                    await OpenReportCenterAsync(null);
                }
                ReportCenterViewControl.FocusSearchBox();
            }
            catch (Exception ex)
            {
                App.Logger.Error("MainWindow", "Ctrl+F shortcut failed.", ex);
            }
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.T)
        {
            OnToggleTheme(sender, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.F5 && _isReportCenterActive)
        {
            ReportCenterViewControl.RefreshArchiveList();
            e.Handled = true;
        }
    }
}
