using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using ITDeviceReporting.App.Controls;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.DataCollection;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.App.ViewModels;

/// <summary>
/// Everything the main window shows and does, without its layout. This file holds the state and the way from choosing a
/// report to its result; <c>MainViewModel.Reports.cs</c> holds the saved reports.
/// </summary>
public sealed partial class MainViewModel : Observable, IDisposable
{
    private readonly ILocalizer _loc;
    private readonly UserPreferences _prefs;
    private readonly bool _isAdmin;
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer _liveTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly Func<LiveDevice> _readLive;
    private CancellationTokenSource? _run;
    private FullDeviceReport? _lastReport;
    private bool _isClosing;
    private bool _disposed;

    public MainViewModel(ILocalizer localizer, UserPreferences preferences, string outputDirectory, bool isAdmin, Func<LiveDevice>? readLive = null)
    {
        _loc = localizer;
        _prefs = preferences;
        _outputDirectory = outputDirectory;
        _isAdmin = isAdmin;
        _readLive = readLive ?? LiveDevice.Read;
        _live = _readLive();

        Modes =
        [
            new ModeChoice(ReportMode.OnePageSummary, "page", OnModeChosen),
            new ModeChoice(ReportMode.Standard, "docs", OnModeChosen),
            new ModeChoice(ReportMode.Advanced, "pulse", OnModeChosen),
        ];
        _mode = Modes.FirstOrDefault(m => m.Key == preferences.LastReportMode) ?? Modes[1];
        _mode.IsChosen = true;

        Options =
        [
            new OptionItem("software", "apps", "home.toggle.software", "home.toggle.softwareTip", () => _prefs.IncludeSoftwareNow, v => Save(() => _prefs.IncludeSoftwareNow = v)),
            new OptionItem("masked", "mask", "home.toggle.masked", "home.toggle.maskedTip", () => _prefs.MaskNow, v => Save(() => _prefs.MaskNow = v)),
            new OptionItem("docx", "word", "home.toggle.docx", "home.toggle.docxTip", () => _prefs.IncludeDocxNow, v => Save(() => _prefs.IncludeDocxNow = v)),
        ];
        AdminOption = new OptionItem("admin", "shield", "home.admin.label", "home.admin.tip", () => _prefs.ReadAsAdministrator, v => Save(() => _prefs.ReadAsAdministrator = v));
        AllOptions = isAdmin ? Options : [.. Options, AdminOption];
        Handover = new HandoverFields();

        StartCommand = new Command(() => _ = RunAsync(Mode.Mode, _prefs.ReadAsAdministrator), () => !IsRunning);
        CancelCommand = new Command(CancelRun, () => IsRunning && !IsCanceling);
        GoCommand = new Command(p => Page = p as string ?? "Home", _ => !IsRunning);
        NewReportCommand = new Command(ShowHome, () => !IsRunning);
        ToggleThemeCommand = new Command(ToggleTheme);
        ToggleLanguageCommand = new Command(ToggleLanguage, () => !IsRunning);
        SettingsCommand = new Command(OpenSettings, () => !IsRunning);
        AboutCommand = new Command(() => new AboutWindow(_loc) { Owner = Owner }.ShowDialog());
        GitHubCommand = new Command(() => ExternalLinkGuard.TryOpenWhitelistedUrl(ExternalLinkGuard.GitHubProfileUrl));
        LinkedInCommand = new Command(() => ExternalLinkGuard.TryOpenWhitelistedUrl(ExternalLinkGuard.LinkedInProfileUrl));
        OpenArchiveCommand = new Command(OpenArchive);
        ClearHandoverCommand = new Command(Handover.Clear);
        UpdateDetailsCommand = new Command(() => { if (_update is not null) new UpdateDialog(_loc, _update) { Owner = Owner }.ShowDialog(); });
        DismissUpdateCommand = new Command(() => HasUpdate = false);
        DismissToastCommand = new Command(() => Toast = string.Empty);

        OpenResultCommand = new Command(OpenResult, () => _lastReport is not null);
        OpenFileCommand = new Command(p => { if (p is string path && File.Exists(path)) ShellLauncher.Open(path); });
        ShareResultCommand = new Command(() => Share(EntryOf(_lastReport)), () => _lastReport is not null);
        CopyResultCommand = new Command(() => _ = CopyAsync(EntryOf(_lastReport)), () => _lastReport is not null);
        HandoverResultCommand = new Command(() => OpenHandover(_lastReport, File.Exists(_lastReport?.Files.JsonPath)), () => _lastReport is not null);
        RetryAsAdminCommand = new Command(() => { if (_lastReport is not null) _ = RunAsync(_lastReport.Mode, asAdministrator: true); }, () => !IsRunning && _lastReport is not null);
        OpenResultFolderCommand = new Command(() => { if (Directory.Exists(_lastReport?.Files.OutputDirectory)) ShellLauncher.OpenFolder(OwnerElement, _loc, _lastReport.Files.OutputDirectory); });
        CopyPathCommand = new Command(CopyPath, () => _lastReport is not null);

        FindCommand = new Command(() => { Page = "Reports"; SearchRequested?.Invoke(); }, () => !IsRunning);
        CreateReportCommands();
        ReportsView = CollectionViewSource.GetDefaultView(Reports);
        ReportsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ReportItem.DayGroup)));

        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); Toast = string.Empty; };
        _liveTimer.Tick += (_, _) => { _live = _readLive(); LiveChanged(); };
        Translate();
        Reload();
    }

    /// <summary>The window in front of which messages open.</summary>
    public Window? Owner { get; set; }

    /// <summary>The window has to close because the program continues as administrator.</summary>
    public event Action? CloseRequested;

    /// <summary>The search field has to get the keyboard.</summary>
    public event Action? SearchRequested;

    private DependencyObject OwnerElement => (DependencyObject?)Owner ?? new DependencyObject();

    // Where the person is ----------------------------------------------------------------------------------------

    private string _page = "Home";

    /// <summary>Home, Device or Reports.</summary>
    public string Page
    {
        get => _page;
        set
        {
            if (!Set(ref _page, value)) return;
            Changed(nameof(IsHomePage));
            Changed(nameof(IsDevicePage));
            Changed(nameof(IsReportsPage));
        }
    }

    /// <summary>The tabs. A screen reader selects a tab without a click, so the selection itself opens the page.</summary>
    public bool IsHomePage
    {
        get => Page == "Home";
        set { if (value) Page = "Home"; }
    }

    public bool IsDevicePage
    {
        get => Page == "Device";
        set { if (value) Page = "Device"; }
    }

    public bool IsReportsPage
    {
        get => Page == "Reports";
        set { if (value) Page = "Reports"; }
    }

    private string _width = "Wide";

    /// <summary>Wide, Medium or Narrow: how much room the window has.</summary>
    public string Width
    {
        get => _width;
        set => Set(ref _width, value);
    }

    public void ShowHome()
    {
        if (IsRunning) return;
        ShowsResult = false;
        Page = "Home";
    }

    // Choices ----------------------------------------------------------------------------------------------------

    public IReadOnlyList<ModeChoice> Modes { get; }

    private ModeChoice _mode;

    public ModeChoice Mode
    {
        get => _mode;
        private set => Set(ref _mode, value);
    }

    private void OnModeChosen(ModeChoice choice)
    {
        foreach (ModeChoice other in Modes)
        {
            if (other != choice) other.IsChosen = false;
        }

        Mode = choice;
        if (_prefs.LastReportMode == choice.Key) return;
        Save(() => _prefs.LastReportMode = choice.Key);
    }

    public IReadOnlyList<OptionItem> Options { get; }

    /// <summary>The options with administrator rights, which are pointless when the program has them already.</summary>
    public IReadOnlyList<OptionItem> AllOptions { get; }

    public OptionItem AdminOption { get; }
    public bool IsAdmin => _isAdmin;
    public HandoverFields Handover { get; }

    /// <summary>What is on, in one line, so folded options stay visible.</summary>
    public string OptionsLine
    {
        get
        {
            List<string> on = AllOptions.Where(o => o.IsOn).Select(o => o.Title).ToList();
            if (Handover.HasValues) on.Add(_loc.Get("home.toggle.handover"));
            return on.Count == 0 ? _loc.Get("home.optionsNone") : _loc.Format("home.optionsOn", string.Join(", ", on));
        }
    }

    private void Save(Action change)
    {
        change();
        _prefs.Save();
        Changed(nameof(OptionsLine));
    }

    private string _outputDirectory;

    public string OutputDirectory
    {
        get => _outputDirectory;
        private set => Set(ref _outputDirectory, value);
    }

    // Commands ---------------------------------------------------------------------------------------------------

    public ICommand StartCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand GoCommand { get; }
    public ICommand NewReportCommand { get; }
    public ICommand ToggleThemeCommand { get; }
    public ICommand ToggleLanguageCommand { get; }
    public ICommand SettingsCommand { get; }
    public ICommand AboutCommand { get; }
    public ICommand GitHubCommand { get; }
    public ICommand LinkedInCommand { get; }
    public ICommand OpenArchiveCommand { get; }
    public ICommand ClearHandoverCommand { get; }
    public ICommand UpdateDetailsCommand { get; }
    public ICommand DismissUpdateCommand { get; }
    public ICommand DismissToastCommand { get; }
    public ICommand OpenResultCommand { get; }
    public ICommand OpenFileCommand { get; }
    public ICommand ShareResultCommand { get; }
    public ICommand CopyResultCommand { get; }
    public ICommand HandoverResultCommand { get; }
    public ICommand RetryAsAdminCommand { get; }
    public ICommand FindCommand { get; }
    public ICommand OpenResultFolderCommand { get; }
    public ICommand CopyPathCommand { get; }

    // The run ----------------------------------------------------------------------------------------------------

    private bool _isRunning;

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (!Set(ref _isRunning, value)) return;
            Changed(nameof(IsIdle));
            Changed(nameof(State));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool IsIdle => !IsRunning;

    /// <summary>Idle, Running or Result: what the part of a layout that makes reports shows.</summary>
    public string State => IsRunning ? "Running" : ShowsResult ? "Result" : "Idle";

    private bool _isCanceling;

    public bool IsCanceling
    {
        get => _isCanceling;
        private set
        {
            if (Set(ref _isCanceling, value)) Changed(nameof(CancelText));
        }
    }

    public string CancelText => _loc.Get(IsCanceling ? "progress.canceling" : "progress.cancel");

    private int _percent;

    public int Percent
    {
        get => _percent;
        private set
        {
            if (Set(ref _percent, value)) Changed(nameof(PercentText));
        }
    }

    public string PercentText => _loc.Format("main.percent", Percent);

    private string _progressText = string.Empty;

    public string ProgressText
    {
        get => _progressText;
        private set => Set(ref _progressText, value);
    }

    private string _progressStep = string.Empty;

    public string ProgressStep
    {
        get => _progressStep;
        private set => Set(ref _progressStep, value);
    }

    /// <summary>What has been read or written so far; the last entry is being worked on.</summary>
    public ObservableCollection<RunStep> RunSteps { get; } = [];

    private void AddRunStep(string text)
    {
        if (RunSteps.Count > 0)
        {
            // A warning repeats the step it belongs to
            if (RunSteps[^1].Text == text) return;
            RunSteps[^1].IsDone = true;
        }

        RunSteps.Add(new RunStep(text));
    }

    public ObservableCollection<string> RunNotes { get; } = [];
    public bool HasRunNotes => RunNotes.Count > 0;

    private void AddRunNote(string note)
    {
        RunNotes.Add(note);
        Changed(nameof(HasRunNotes));
    }

    public async Task RunAsync(ReportMode mode, bool asAdministrator)
    {
        if (IsRunning) return;
        try
        {
            OutputDirectory = PathSecurity.ValidateOutputDirectory(OutputDirectory);
        }
        catch (Exception ex)
        {
            App.Logger.Warning("ReportGeneration", $"Output directory validation failed: {ex.GetType().Name}");
            Inform("result.errorTitle", "error.outputNotWritable", DialogKind.Warning);
            return;
        }

        if (asAdministrator && !_isAdmin && !ContinueHere(mode)) return;

        _isClosing = false;
        ShowsResult = false;
        RunSteps.Clear();
        RunNotes.Clear();
        Changed(nameof(HasRunNotes));
        Percent = 0;
        ProgressText = _loc.Get("progress.step.init");
        AddRunStep(ProgressText);
        ProgressStep = string.Empty;
        IsCanceling = false;
        IsRunning = true;
        Page = "Home";
        _run?.Dispose();
        _run = new CancellationTokenSource();

        try
        {
            FullDeviceReport report = await ReportRunner.RunAsync(
                new ReportOptions
                {
                    Mode = mode,
                    LanguageCode = _loc.LanguageCode,
                    OutputDirectory = OutputDirectory,
                    IsAdministrator = _isAdmin,
                    TargetUser = ElevationHelper.GetCurrentUserDisplay(),
                    ComputerName = Environment.MachineName,
                    UseStructuredArchive = true,
                    IncludeDocx = _prefs.IncludeDocxNow,
                    IncludeInstalledSoftware = _prefs.IncludeSoftwareNow,
                    MaskSensitiveData = _prefs.MaskNow,
                    EnableNetworkProbe = _prefs.NetworkProbeNow,
                    Handover = Handover.ToMetadata(),
                },
                _loc,
                new Progress<ReportProgress>(OnProgress),
                _run.Token);
            IsRunning = false;
            ShowResult(report);
        }
        catch (OperationCanceledException)
        {
            App.Logger.Info("ReportGeneration", "Report generation canceled.");
            IsRunning = false;
            if (!_isClosing) Page = "Home";
        }
        catch (Exception ex)
        {
            App.Logger.Error("ReportGeneration", "Report generation failed.", ex);
            IsRunning = false;
            Page = "Home";
            Inform("result.errorTitle", ex is UnauthorizedAccessException ? "error.outputNotWritable" : "error.unexpectedMessage", DialogKind.Warning);
        }
        finally
        {
            IsRunning = false;
        }
    }

    private void OnProgress(ReportProgress progress)
    {
        if (!IsRunning) return;
        Percent = progress.Percent;
        ProgressText = progress.StepMessage;
        AddRunStep(ProgressText);
        ProgressStep = _loc.Format("progress.stepCounter", progress.CurrentStep, progress.TotalSteps);
        if (progress.LatestWarning is { } warning) AddRunNote(Describe(warning));
    }

    /// <summary>Shows the reading state without reading anything, for tests and pictures. Null ends it.</summary>
    internal void PretendToRun(int? percent)
    {
        IsRunning = percent is not null;
        Percent = percent ?? 0;
        ProgressText = percent is null ? string.Empty : _loc.Get("progress.step.telemetry");
        ProgressStep = percent is null ? string.Empty : _loc.Format("progress.stepCounter", 4, 9);
        RunSteps.Clear();
        foreach (string step in percent is null ? [] : (string[])["init", "core", "peripherals", "telemetry"]) AddRunStep(_loc.Get($"progress.step.{step}"));
        Page = "Home";
    }

    /// <summary>True when the report is made in this window, false when the program continues as administrator or the person stopped.</summary>
    private bool ContinueHere(ReportMode mode)
    {
        // Names never go on a command line (other users could see them), so the elevated window starts without them.
        if (Handover.HasValues &&
            !AppDialog.Confirm(OwnerElement, _loc, _loc.Get("home.admin.label"), _loc.Get("uac.handoverNote"), _loc.Get("uac.elevate")))
        {
            return false;
        }

        ElevationResult elevation = ElevationHelper.TryRestartElevated(_loc.LanguageCode, mode, OutputDirectory, autoRun: true, _prefs.IncludeSoftwareNow, _prefs.IncludeDocxNow, _prefs.MaskNow, _prefs.NetworkProbeNow);
        if (elevation == ElevationResult.Started)
        {
            CloseRequested?.Invoke();
            return false;
        }

        bool declined = elevation == ElevationResult.Declined;
        if (!declined) App.Logger.Warning("Elevation", "Windows could not start the program as administrator.");
        Inform(declined ? "uac.declinedTitle" : "uac.failedTitle", declined ? "uac.declinedInfo" : "uac.failedInfo", declined ? DialogKind.Info : DialogKind.Warning);
        return true;
    }

    private void CancelRun()
    {
        IsCanceling = true;
        _run?.Cancel();
    }

    public void CancelBecauseClosing()
    {
        _isClosing = true;
        _run?.Cancel();
    }

    // The result -------------------------------------------------------------------------------------------------

    public FullDeviceReport? LastReport => _lastReport;

    private bool _showsResult;

    /// <summary>The report made in this session is on screen.</summary>
    public bool ShowsResult
    {
        get => _showsResult;
        private set
        {
            if (Set(ref _showsResult, value)) Changed(nameof(State));
        }
    }

    public DeviceCard? ResultDevice { get; private set; }
    public string ResultLine { get; private set; } = string.Empty;
    public string ResultFolder { get; private set; } = string.Empty;
    public string ResultFormats { get; private set; } = string.Empty;
    public string ResultPdfNote { get; private set; } = string.Empty;
    public IReadOnlyList<ResultFile> ResultFiles { get; private set; } = [];
    public IReadOnlyList<string> ResultWarnings { get; private set; } = [];
    public string ResultWarningsLine { get; private set; } = string.Empty;
    public bool ResultLacksAdmin { get; private set; }
    public bool HasResult => _lastReport is not null;

    /// <summary>Shows a finished report and puts it at the top of the list.</summary>
    public void ShowResult(FullDeviceReport report)
    {
        _lastReport = report;
        FillResult();
        Reload(report.Files.ReportId);
        ShowsResult = true;
        Page = "Home";
        CommandManager.InvalidateRequerySuggested();
    }

    private void FillResult()
    {
        if (_lastReport is not { } report) return;
        string mode = _loc.Get(report.Mode switch
        {
            ReportMode.OnePageSummary => "center.mode.onePage",
            ReportMode.Advanced => "center.mode.advanced",
            _ => "center.mode.standard",
        });
        ResultDevice = new DeviceCard(report, _loc);
        ResultLine = $"{report.ComputerName}, {mode}, {report.GeneratedAt.ToLocalTime().ToString("g", CultureInfo.GetCultureInfo(_loc.LanguageCode))}";
        ResultFolder = report.Files.OutputDirectory;
        ResultFiles = new (string Format, string? Path)[]
        {
            ("PDF", report.Files.PdfPath), ("HTML", report.Files.HtmlPath), ("DOCX", report.Files.DocxPath), ("JSON", report.Files.JsonPath), ("CSV", report.Files.CsvPath),
        }
            .Where(f => !string.IsNullOrWhiteSpace(f.Path) && File.Exists(f.Path))
            .Select(f => new ResultFile(f.Format, Path.GetFileName(f.Path!), f.Path!, _loc.Format("result.openFileNamed", f.Format)))
            .ToList();
        ResultFormats = string.Join(", ", ResultFiles.Select(f => f.Format));
        ResultPdfNote = ResultFiles.All(f => f.Format != "PDF") ? report.Files.PdfSkippedReason ?? string.Empty : string.Empty;
        ResultWarnings = report.Warnings.Select(Describe).ToList();
        ResultWarningsLine = ResultWarnings.Count == 0 ? string.Empty : _loc.Format("main.warnings", ResultWarnings.Count);
        ResultLacksAdmin = !report.IsAdministrator;
        Changed(string.Empty);
    }

    private static string Describe(CollectionWarning warning) => $"{warning.FieldName}: {warning.Reason}";

    private void OpenResult()
    {
        string? path = File.Exists(_lastReport?.Files.PdfPath) ? _lastReport.Files.PdfPath : _lastReport?.Files.HtmlPath;
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path)) ShellLauncher.Open(path);
    }

    private void CopyPath()
    {
        try
        {
            Clipboard.SetText(ResultFolder);
            Say("result.copied");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            Say("share.copy.failed", isError: true);
        }
    }

    // The window -------------------------------------------------------------------------------------------------

    public string AppTitle => _loc.Get("app.fullTitle");
    public string Version => $"v{ITDeviceReporting.Core.AppInfo.Version}";
    public string OtherLanguage => _loc.LanguageCode == JsonLocalizer.TurkishCode ? "EN" : "TR";
    public string OtherLanguageName => _loc.LanguageCode == JsonLocalizer.TurkishCode ? "English" : "Türkçe";
    public bool IsDark => ThemeManager.CurrentTheme == AppTheme.Dark;
    public string ThemeIcon => IsDark ? "sun" : "moon";
    public string OtherTheme => _loc.Get(IsDark ? "theme.light" : "theme.dark");

    private LiveDevice _live;

    public LiveDevice Live => _live;
    public string LiveUptime => _live.UptimeText(_loc);
    public string LiveMemory => _live.MemoryText(_loc);
    public string LiveDrive => _live.DriveText(_loc);
    public string LiveMemoryPercent => _loc.Format("main.percent", (int)Math.Round(_live.MemoryUsedPercent));
    public string LiveDrivePercent => _loc.Format("main.percent", (int)Math.Round(_live.DriveUsedPercent));

    private void LiveChanged()
    {
        Changed(nameof(Live));
        Changed(nameof(LiveUptime));
        Changed(nameof(LiveMemory));
        Changed(nameof(LiveDrive));
        Changed(nameof(LiveMemoryPercent));
        Changed(nameof(LiveDrivePercent));
    }

    /// <summary>Reads the few live figures again while somebody can see them.</summary>
    public void KeepLive(bool on)
    {
        if (on) _liveTimer.Start();
        else _liveTimer.Stop();
    }

    private string _toast = string.Empty;

    /// <summary>A short answer to an action, gone after a few seconds.</summary>
    public string Toast
    {
        get => _toast;
        private set => Set(ref _toast, value);
    }

    private bool _toastIsError;

    public bool ToastIsError
    {
        get => _toastIsError;
        private set => Set(ref _toastIsError, value);
    }

    private void Say(string key, bool isError = false)
    {
        ToastIsError = isError;
        Toast = _loc.Get(key);
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    /// <summary>Stays until the person closes it: reports that seem to be missing have to be explained.</summary>
    public void TellFolderIsAway(string folder)
    {
        ToastIsError = true;
        Toast = _loc.Format("main.folderAway", folder, OutputDirectory);
    }

    private void Inform(string titleKey, string messageKey, DialogKind kind = DialogKind.Info) =>
        AppDialog.Inform(OwnerElement, _loc, _loc.Get(titleKey), _loc.Get(messageKey), kind);

    private void ToggleTheme()
    {
        _prefs.Theme = ThemeManager.Toggle().ToString();
        _prefs.Save();
        OnThemeChanged();
    }

    public void OnThemeChanged()
    {
        Changed(nameof(IsDark));
        Changed(nameof(ThemeIcon));
        Changed(nameof(OtherTheme));
    }

    private void ToggleLanguage()
    {
        string next = _loc.LanguageCode == JsonLocalizer.TurkishCode ? JsonLocalizer.EnglishCode : JsonLocalizer.TurkishCode;
        _loc.SetLanguage(next);
        _prefs.LanguageCode = next;
        _prefs.Save();
        Translate();
        CreateItems();
        BuildList();
    }

    private void Translate()
    {
        Texts.Current.Use(_loc);
        foreach (ModeChoice mode in Modes) mode.Translate(_loc);
        foreach (OptionItem option in Options) option.Translate(_loc);
        AdminOption.Translate(_loc);
        Handover.Translate(_loc);
        FillResult();
        Changed(string.Empty);
    }

    private void OpenArchive()
    {
        try
        {
            Directory.CreateDirectory(OutputDirectory);
            ShellLauncher.OpenFolder(OwnerElement, _loc, OutputDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            App.Logger.Error("AppLifecycle", "Failed to open archive folder.", ex);
            Say("error.outputNotWritable", isError: true);
        }
    }

    private void OpenSettings()
    {
        var window = new SettingsWindow(_loc, OutputDirectory, ThemeManager.CurrentTheme, _prefs.IncludeDocxNow, _prefs.IncludeSoftwareNow, _prefs.MaskNow,
            _prefs.CheckUpdatesOnStartup, _prefs.NetworkProbeNow, _prefs.DeveloperModeEnabled, _prefs.VerboseDiagnosticLogging, _lastReport)
        {
            Owner = Owner,
        };
        if (window.ShowDialog() != true) return;

        // An unchanged folder is not saved: it may only stand in for a saved one on a server that is out of reach today
        if (!OutputDirectory.Equals(window.SelectedOutputDirectory, StringComparison.OrdinalIgnoreCase))
        {
            OutputDirectory = window.SelectedOutputDirectory;
            _prefs.OutputDirectory = OutputDirectory.Equals(ElevationHelper.ResolveDefaultReportsDirectory(), StringComparison.OrdinalIgnoreCase) ? null : OutputDirectory;
            Toast = string.Empty;
        }

        _prefs.LanguageCode = _loc.LanguageCode;
        _prefs.Theme = window.SelectedTheme.ToString();
        _prefs.IncludeDocxNow = window.IncludeDocx;
        _prefs.IncludeSoftwareNow = window.IncludeInstalledSoftware;
        _prefs.MaskNow = window.MaskSensitiveData;
        _prefs.CheckUpdatesOnStartup = window.CheckUpdatesOnStartup;
        _prefs.NetworkProbeNow = window.EnableNetworkProbe;
        _prefs.DeveloperModeEnabled = window.DeveloperModeEnabled;
        _prefs.VerboseDiagnosticLogging = window.VerboseDiagnosticLogging;
        _prefs.Save();
        App.Logger.DebugLoggingEnabled = _prefs.DeveloperModeEnabled && _prefs.VerboseDiagnosticLogging;
        if (window.SelectedTheme != ThemeManager.CurrentTheme) ThemeManager.Apply(window.SelectedTheme);
        OnThemeChanged();
        Translate();
        Reload();
    }

    // Updates ----------------------------------------------------------------------------------------------------

    private UpdateCheckResult? _update;
    private bool _hasUpdate;

    public bool HasUpdate
    {
        get => _hasUpdate;
        private set => Set(ref _hasUpdate, value);
    }

    public string UpdateText => _update is null ? string.Empty : _loc.Format("update.bannerText", _update.LatestVersion);

    /// <summary>Only when the person switched it on: the program makes no network call by itself.</summary>
    public async Task CheckForUpdatesAsync(CancellationToken token)
    {
        if (!_prefs.CheckUpdatesOnStartup) return;
        try
        {
            UpdateCheckResult result = await new UpdateCheckService().CheckOnceAsync(ITDeviceReporting.Core.AppInfo.Version, token);
            if (!result.Succeeded || !result.IsUpdateAvailable) return;
            _update = result;
            Changed(nameof(UpdateText));
            HasUpdate = true;
        }
        catch (Exception ex)
        {
            App.Logger.Warning("UpdateCheck", $"The update check failed ({ex.GetType().Name}).");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _toastTimer.Stop();
        _liveTimer.Stop();
        _run?.Cancel();
        _run?.Dispose();
        GC.SuppressFinalize(this);
    }
}
