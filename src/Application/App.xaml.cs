using System.Windows;
using System.Windows.Threading;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.DataCollection;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.App;

public partial class App : System.Windows.Application
{
    public static SafeDiagnosticLogger Logger { get; } = new();

    private JsonLocalizer? _activeLocalizer;

    protected override async void OnStartup(StartupEventArgs e)
    {
        RegisterGlobalExceptionHandlers();
        base.OnStartup(e);

        Logger.Info("AppLifecycle", "Application starting.");
        SafeTempFile.CleanupStaleTempFiles();

        LaunchArguments launch = CommandLineGuard.Parse(e.Args);
        UserPreferences prefs = UserPreferences.Load();

        string outputDir = ResolveInitialOutputDirectory(launch.OutputDirectory, prefs.OutputDirectory);

        // Headless silent CLI mode (ideal for GPO, Intune, SCCM fleet automation — opens zero windows)
        if (launch.Silent)
        {
            await RunSilentAsync(launch, prefs, outputDir);
            return;
        }

        // Apply persisted Light/Dark theme before displaying any window
        ThemeManager.Apply(ThemeManager.Parse(prefs.Theme));

        var localizer = new JsonLocalizer(launch.LanguageCode ?? prefs.LanguageCode ?? JsonLocalizer.TurkishCode);
        _activeLocalizer = localizer;

        string selectedLang;
        if (!string.IsNullOrWhiteSpace(launch.LanguageCode))
        {
            selectedLang = launch.LanguageCode;
        }
        else if (!launch.ChooseLanguage && !string.IsNullOrWhiteSpace(prefs.LanguageCode))
        {
            // Skip language picker on subsequent launches; top bar provides instant TR/EN switching
            selectedLang = prefs.LanguageCode;
        }
        else
        {
            var langWin = new LanguageWindow(localizer);
            bool? ok = langWin.ShowDialog();
            if (ok != true || string.IsNullOrWhiteSpace(langWin.SelectedLanguageCode))
            {
                Logger.Info("AppLifecycle", "User closed language selection window.");
                Shutdown(0);
                return;
            }

            selectedLang = langWin.SelectedLanguageCode;
            prefs.LanguageCode = selectedLang;
            prefs.Save();
        }

        localizer.SetLanguage(selectedLang);

        ReportMode? autoRunMode = ResolveMode(launch.Mode, launch.AutoRun);

        var mainWindow = new MainWindow(
            localizer,
            outputDir,
            prefs,
            autoRunMode,
            launch.IncludeInstalledSoftware ? true : null,
            launch.IncludeDocx,
            launch.MaskSensitiveData ? true : null);
        MainWindow = mainWindow;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        mainWindow.Show();
    }

    private async Task RunSilentAsync(LaunchArguments launch, UserPreferences prefs, string outputDir)
    {
        string lang = launch.LanguageCode ?? prefs.LanguageCode ?? JsonLocalizer.TurkishCode;
        var localizer = new JsonLocalizer(lang);
        _activeLocalizer = localizer;

        ReportMode mode = ResolveMode(launch.Mode, autoRun: true) ?? ReportMode.Standard;
        bool isAdmin = ElevationHelper.IsAdministrator();
        bool includeSoftware = launch.IncludeInstalledSoftware || prefs.IncludeInstalledSoftware;
        bool includeDocx = launch.IncludeDocx ?? prefs.IncludeDocx;
        bool maskSensitive = launch.MaskSensitiveData || prefs.MaskSensitiveData;

        var wmi = new WmiClient();
        try
        {
            Logger.Info("SilentCli", $"Starting headless report (Mode={mode}, Lang={lang}, Admin={isAdmin}, Docx={includeDocx}, Software={includeSoftware}).");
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
                new JsonReportGenerator());

            var options = new ReportOptions
            {
                Mode = mode,
                LanguageCode = lang,
                OutputDirectory = outputDir,
                IsAdministrator = isAdmin,
                TargetUser = ElevationHelper.GetCurrentUserDisplay(),
                ComputerName = Environment.MachineName,
                UseStructuredArchive = true,
                IncludeDocx = includeDocx,
                IncludeInstalledSoftware = includeSoftware,
                MaskSensitiveData = maskSensitive
            };

            FullDeviceReport report = await orchestrator.RunAsync(options, localizer);
            Logger.Info("SilentCli", $"Headless report completed (ReportId={report.Files.ReportId}, Warnings={report.Warnings.Count}).");
            Shutdown(0);
        }
        catch (Exception ex)
        {
            Logger.Error("SilentCli", "Headless report generation failed.", ex);
            Shutdown(1);
        }
        finally
        {
            wmi.ClearCache();
        }
    }

    private static ReportMode? ResolveMode(string? rawMode, bool autoRun)
    {
        if (!autoRun || string.IsNullOrWhiteSpace(rawMode)) return null;
        if (rawMode.Equals("OnePageSummary", StringComparison.OrdinalIgnoreCase)) return ReportMode.OnePageSummary;
        if (rawMode.Equals("Advanced", StringComparison.OrdinalIgnoreCase)) return ReportMode.Advanced;
        return ReportMode.Standard;
    }

    private static string ResolveInitialOutputDirectory(string? launchOut, string? savedOut)
    {
        if (!string.IsNullOrWhiteSpace(launchOut))
        {
            return launchOut;
        }

        if (!string.IsNullOrWhiteSpace(savedOut))
        {
            try
            {
                return PathSecurity.ValidateOutputDirectory(savedOut);
            }
            catch
            {
                // Saved folder no longer exists or is not writable; fall back to default Reports archive
            }
        }

        return ElevationHelper.ResolveDefaultReportsDirectory();
    }

    private void RegisterGlobalExceptionHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Logger.Error("UnhandledError", "UI thread unhandled exception", e.Exception);
        string title = _activeLocalizer?.Get("error.unexpectedTitle") ?? "Unexpected Application Error";
        string msg = _activeLocalizer?.Get("error.unexpectedMessage") ?? "An unexpected error occurred.";
        MessageBox.Show(msg, title, MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            Logger.Error("UnhandledError", $"AppDomain unhandled exception (IsTerminating={e.IsTerminating})", ex);
        }
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Logger.Error("UnhandledError", "Unobserved background task exception", e.Exception);
        e.SetObserved();
    }
}
