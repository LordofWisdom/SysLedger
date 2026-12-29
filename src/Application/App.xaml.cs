using System.Windows;
using System.Windows.Threading;
using ITDeviceReporting.Core.Inventory;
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
    private volatile bool _isSilentMode;
    private string? _resultFile;
    private readonly System.Diagnostics.Stopwatch _sessionStopwatch = System.Diagnostics.Stopwatch.StartNew();

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _sessionStopwatch.Stop();
            Logger.RecordMetric("AppSession", _sessionStopwatch.ElapsedMilliseconds, succeeded: e.ApplicationExitCode == 0, context: _isSilentMode ? "Silent" : "Interactive");
            Logger.Info("AppLifecycle", $"Application shutting down (ExitCode={e.ApplicationExitCode}).", "APP_SHUTDOWN", $"ExitCode={e.ApplicationExitCode}");
        }
        catch
        {
            // Logging must never block shutdown
        }

        base.OnExit(e);
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        RegisterGlobalExceptionHandlers();
        base.OnStartup(e);

        try
        {
            Logger.Info("AppLifecycle", "Application starting.");
            if (SessionUser.Current.IsOtherAccount)
            {
                Logger.Info("AppLifecycle", "The program runs under another account than the person signed in to Windows; reports are made for that person.", "OTHER_ACCOUNT");
            }
            SafeTempFile.CleanupStaleTempFiles();

            LaunchArguments launch = CommandLineGuard.Parse(e.Args);
            _isSilentMode = launch.Silent;
            UserPreferences prefs = UserPreferences.Load();
            Logger.DebugLoggingEnabled = prefs.DeveloperModeEnabled && prefs.VerboseDiagnosticLogging;
            if (launch.IgnoredArguments.Count > 0)
            {
                Logger.Warning("AppLifecycle", $"Arguments not understood: {string.Join(", ", launch.IgnoredArguments)}.");
            }

            // Checked before any work: a caller that asks for a result file relies on it.
            bool headless = launch.Silent || !string.IsNullOrWhiteSpace(launch.ExportInventorySource);
            if (headless && launch.ResultFile is not null)
            {
                _isSilentMode = true;
                _resultFile = InvalidRunArgumentException.CheckPath(() => RunResult.ValidatePath(launch.ResultFile));
            }

            // Offline inventory export (Snipe-IT CSV / JSON) from saved reports: no window, no data collection, no network.
            if (!string.IsNullOrWhiteSpace(launch.ExportInventorySource))
            {
                _isSilentMode = true;
                RunInventoryExport(launch);
                return;
            }

            string outputDir = ResolveInitialOutputDirectory(launch, prefs.OutputDirectory, out string unreachable);

            // Headless silent CLI mode (ideal for GPO, Intune, SCCM fleet automation — opens zero windows)
            if (launch.Silent)
            {
                await RunSilentAsync(launch, prefs, outputDir);
                return;
            }

            prefs.UseStartArguments(launch);
            prefs.BackUpBeforeFirstRunOf(ITDeviceReporting.Core.AppInfo.Version);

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

            var mainWindow = new MainWindow(localizer, outputDir, prefs, autoRunMode);
            if (unreachable.Length > 0) mainWindow.Model.TellFolderIsAway(unreachable);
            MainWindow = mainWindow;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            mainWindow.Show();
        }
        catch (Exception ex)
        {
            Logger.Error("AppLifecycle", "Fatal startup failure.", ex);
            if (!_isSilentMode)
            {
                string title = _activeLocalizer?.Get("error.unexpectedTitle") ?? "Unexpected Application Error";
                string msg = _activeLocalizer?.Get("error.unexpectedMessage") ?? "An unexpected error occurred.";
                MessageBox.Show(msg, title, MessageBoxButton.OK, MessageBoxImage.Error);
            }

            // A caller without a window relies on the result file, also when the run never began
            if (_isSilentMode) Finish(RunResult.Failed("report", ex, []));
            else Shutdown(RunExitCode.Failed);
        }
    }

    private void RunInventoryExport(LaunchArguments launch)
    {
        try
        {
            string source = InvalidRunArgumentException.CheckPath(() => System.IO.Path.GetFullPath(launch.ExportInventorySource!));
            if (!System.IO.Directory.Exists(source))
            {
                Logger.Error("InventoryExport", "Source folder does not exist.", null);
                Finish(RunResult.Failed("inventory-export", new System.IO.DirectoryNotFoundException(), launch.IgnoredArguments));
                return;
            }

            string output = InvalidRunArgumentException.CheckPath(() => PathSecurity.ValidateOutputDirectory(launch.OutputDirectory ?? source));
            InventoryExportFormat format = launch.ExportFormat switch
            {
                "snipeit" => InventoryExportFormat.SnipeIt,
                "json" => InventoryExportFormat.Json,
                _ => InventoryExportFormat.Both,
            };

            InventoryExportResult result = InventoryExporter.Export(source, output, format);
            Logger.Info("InventoryExport", $"Inventory export completed (Reports={result.ReportsRead}, Devices={result.DeviceCount}, Skipped={result.Skipped.Count}).");
            Finish(new RunResult
            {
                Action = "inventory-export",
                Succeeded = true,
                DeviceCount = result.DeviceCount,
                WarningCount = result.Skipped.Count,
                IgnoredArguments = launch.IgnoredArguments,
                Files = RunResult.Relative(output, result.SnipeItCsvPath, result.JsonPath),
            });
        }
        catch (Exception ex)
        {
            Logger.Error("InventoryExport", "Inventory export failed.", ex);
            Finish(RunResult.Failed("inventory-export", ex, launch.IgnoredArguments));
        }
    }

    /// <summary>Writes the result file when one was asked for, then ends with the exit code of the run.</summary>
    private void Finish(RunResult result)
    {
        int exitCode = result.ExitCode;
        if (_resultFile is not null)
        {
            try
            {
                result.Write(_resultFile);
            }
            catch (Exception ex)
            {
                Logger.Error("RunResult", "The result file could not be written.", ex);
                if (exitCode == RunExitCode.Success) exitCode = RunExitCode.For(ex);
            }
        }

        Shutdown(exitCode);
    }

    private async Task RunSilentAsync(LaunchArguments launch, UserPreferences prefs, string outputDir)
    {
        var wmi = new WmiClient(Logger);
        try
        {
            outputDir = InvalidRunArgumentException.CheckPath(() => PathSecurity.ValidateOutputDirectory(outputDir));
            string lang = launch.LanguageCode ?? prefs.LanguageCode ?? JsonLocalizer.TurkishCode;
            var localizer = new JsonLocalizer(lang);
            _activeLocalizer = localizer;

            ReportMode mode = ResolveMode(launch.Mode, autoRun: true) ?? ReportMode.Standard;
            bool isAdmin = ElevationHelper.IsAdministrator();
            bool includeSoftware = launch.IncludeInstalledSoftwareOverride ?? prefs.IncludeInstalledSoftware;
            bool includeDocx = launch.IncludeDocx ?? prefs.IncludeDocx;
            bool maskSensitive = launch.MaskSensitiveDataOverride ?? prefs.MaskSensitiveData;
            bool enableNetProbe = launch.EnableNetworkProbe ?? prefs.EnableNetworkProbe;

            Logger.Info("SilentCli", $"Starting headless report (Mode={mode}, Lang={lang}, Admin={isAdmin}, Docx={includeDocx}, Software={includeSoftware}, NetProbe={enableNetProbe}).");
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
                Logger);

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
                MaskSensitiveData = maskSensitive,
                EnableNetworkProbe = enableNetProbe
            };

            FullDeviceReport report = await orchestrator.RunAsync(options, localizer);
            Logger.Info("SilentCli", $"Headless report completed (ReportId={report.Files.ReportId}, Warnings={report.Warnings.Count}).");
            Finish(RunResult.ForReport(report, launch.IgnoredArguments));
        }
        catch (Exception ex)
        {
            Logger.Error("SilentCli", "Headless report generation failed.", ex);
            Finish(RunResult.Failed("report", ex, launch.IgnoredArguments));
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

    /// <summary>
    /// The folder of the arguments, then the saved one, then the usual one. A window opens with the next one when a folder is
    /// out of reach (a server without the company network) and says so; without a window a wrong argument is a failure.
    /// </summary>
    private static string ResolveInitialOutputDirectory(LaunchArguments launch, string? savedOut, out string unreachable)
    {
        unreachable = string.Empty;
        if (!string.IsNullOrWhiteSpace(launch.OutputDirectory))
        {
            if (launch.Silent) return launch.OutputDirectory;
            try
            {
                return ElevationHelper.ValidateReportsDirectory(launch.OutputDirectory);
            }
            catch (Exception ex)
            {
                Logger.Error("AppLifecycle", "The report folder in the arguments cannot be used.", ex);
                unreachable = launch.OutputDirectory;
            }
        }

        try
        {
            return ElevationHelper.ResolveReportsDirectory(savedOut);
        }
        catch (Exception ex)
        {
            Logger.Error("AppLifecycle", "The saved report folder cannot be used; the default folder is used.", ex);
            if (unreachable.Length == 0) unreachable = savedOut ?? string.Empty;
            return ElevationHelper.ResolveDefaultReportsDirectory();
        }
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
        e.Handled = true;
        if (_isSilentMode || MainWindow is null)
        {
            Shutdown(1);
            return;
        }

        string title = _activeLocalizer?.Get("error.unexpectedTitle") ?? "Unexpected Application Error";
        string msg = _activeLocalizer?.Get("error.unexpectedMessage") ?? "An unexpected error occurred.";
        MessageBox.Show(MainWindow, msg, title, MessageBoxButton.OK, MessageBoxImage.Error);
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
