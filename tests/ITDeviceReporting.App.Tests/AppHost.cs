using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ITDeviceReporting.App;
using ITDeviceReporting.App.Controls;
using ITDeviceReporting.App.ViewModels;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.App.Tests;

/// <summary>One WPF thread for all tests, with synthetic reports in a temporary folder.</summary>
public sealed class AppHost : IDisposable
{
    public const string Name = "App";
    private readonly Thread _thread;
    private readonly BindingErrors _errors = new();

    public AppHost()
    {
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            Dispatcher = Dispatcher.CurrentDispatcher;
            var application = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (string name in (string[])["LightTheme", "Controls", "Parts"])
            {
                application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/SysLedger;component/Themes/{name}.xaml") });
            }

            PresentationTraceSources.Refresh();
            PresentationTraceSources.DataBindingSource.Listeners.Add(_errors);
            PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
            Dispatcher.BeginInvoke(ready.Set);
            Dispatcher.Run();
        });
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.IsBackground = true;
        _thread.Start();
        ready.Wait();
        Motion.IsStill = true;
        ReportPreview.IsOff = true;
        Archives = new Dictionary<string, string>
        {
            ["tr-TR"] = SampleReports.Create(Path.Combine(Folder, "tr"), "tr-TR"),
            ["en-US"] = SampleReports.Create(Path.Combine(Folder, "en"), "en-US"),
            ["empty"] = Directory.CreateDirectory(Path.Combine(Folder, "empty")).FullName,
        };
    }

    /// <summary>Pictures show the folder, so it can be set for them: a temporary folder contains the name of the user.</summary>
    public static string Folder { get; } = Path.Combine(Environment.GetEnvironmentVariable("SYSLEDGER_PICTURES_DATA") ?? Path.GetTempPath(), $"sysledger-app-{Environment.ProcessId}");

    public Dispatcher Dispatcher { get; private set; } = null!;

    public IReadOnlyDictionary<string, string> Archives { get; }

    /// <summary>Runs before any code of the program, which reads the folder of the settings once.</summary>
    [ModuleInitializer]
    internal static void UseOwnSettings() => UserDataFolder.UseFolder(Path.Combine(Folder, "settings"));

    /// <summary>Opens the program outside the screens, does something with it and closes it. Binding errors fail the test.</summary>
    public void With(AppTheme theme, string language, double width, double height, Action<MainWindow> action, string? archive = null, string? path = null) => Dispatcher.Invoke(() =>
    {
        ThemeManager.Apply(theme);
        _errors.Lines.Clear();
        var window = new MainWindow(new JsonLocalizer(language), path ?? Archives[archive ?? language], new UserPreferences { LanguageCode = language, Theme = theme.ToString() }, readLive: Live)
        {
            Left = -20000, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false,
            MinWidth = 100, MinHeight = 100, Width = width, Height = height,
        };
        try
        {
            window.Show();
            Settle();
            action(window);
            Settle();
        }
        finally
        {
            window.Close();
            Settle();
        }

        Assert.True(_errors.Lines.Count == 0, $"{theme} {language}: " + string.Join(Environment.NewLine, _errors.Lines.Distinct().Take(12)));
    });

    /// <summary>Runs something with the colors of a theme, without a window.</summary>
    public void Styled(AppTheme theme, Action action, bool contrast = false) => Dispatcher.Invoke(() =>
    {
        ThemeManager.HighContrastOverride = contrast;
        ThemeManager.Apply(theme);
        try { action(); }
        finally { ThemeManager.HighContrastOverride = null; }
    });

    /// <summary>The same for a window that opens from the main window.</summary>
    public void WithOther(AppTheme theme, string language, string name, Action<Window> action) => Dispatcher.Invoke(() =>
    {
        ThemeManager.Apply(theme);
        _errors.Lines.Clear();
        Window window = OtherWindows.Create(name, new JsonLocalizer(language), Archives[language]);
        window.Left = -20000;
        window.Top = 0;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        try
        {
            window.Show();
            Settle();
            action(window);
            Settle();
        }
        finally
        {
            window.Close();
            Settle();
        }

        Assert.True(_errors.Lines.Count == 0, $"{theme} {language} {name}: " + string.Join(Environment.NewLine, _errors.Lines.Distinct().Take(12)));
    });

    /// <summary>Waits until everything is bound, measured and drawn.</summary>
    public static void Settle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

    public static LiveDevice Live() => new("CORP-LT-07", new TimeSpan(2, 5, 12, 0), 46, 15.8, 57, 204, 475);

    public static void Save(FrameworkElement element, string path)
    {
        double scale = 1;
        var picture = new RenderTargetBitmap((int)(element.ActualWidth * scale), (int)(element.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(element);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using FileStream file = File.Create(path);
        encoder.Save(file);
    }

    public void Dispose()
    {
        Dispatcher.InvokeShutdown();
        _thread.Join(TimeSpan.FromSeconds(10));
        try { Directory.Delete(Folder, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private sealed class BindingErrors : TraceListener
    {
        public List<string> Lines { get; } = [];

        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message) => Lines.Add(message ?? string.Empty);
    }
}

/// <summary>A process can have one WPF application only, so all test classes share it.</summary>
[CollectionDefinition(AppHost.Name)]
public sealed class AppTests : ICollectionFixture<AppHost>;

/// <summary>Reports of invented computers, written like the program writes them.</summary>
internal static class SampleReports
{
    public static string Create(string folder, string language, params string[] devices)
    {
        var loc = new JsonLocalizer(language);
        var archive = new ReportArchiveService();
        ReportArchiveService.EnsureStructure(folder);
        DateTimeOffset now = DateTimeOffset.Now;
        DateTimeOffset today = now.Hour >= 1 ? now.AddMinutes(-40) : now;
        (string Device, ReportMode Mode, DateTimeOffset Time, bool Problems)[] plan =
        [
            ("CORP-LT-07", ReportMode.Advanced, today, true),
            ("CORP-LT-07", ReportMode.Standard, now.AddDays(-1), false),
            ("CORP-LT-11", ReportMode.OnePageSummary, now.AddDays(-3), false),
            ("CORP-DT-12", ReportMode.Advanced, now.AddDays(-5), false),
            ("CORP-LT-11", ReportMode.Standard, now.AddDays(-13), false),
            ("CORP-LT-07", ReportMode.Advanced, now.AddDays(-45), true),
            ("CORP-DT-12", ReportMode.OnePageSummary, now.AddDays(-61), false),
        ];
        foreach ((string device, ReportMode mode, DateTimeOffset time, bool problems) in plan.Where(p => devices.Length == 0 || devices.Contains(p.Device)).Concat(devices.Where(d => plan.All(p => p.Device != d)).Select(d => (d, ReportMode.Advanced, today, false))))
        {
            FullDeviceReport report = Load(device, mode, time, problems, loc);
            string name = $"{device}_{mode switch { ReportMode.OnePageSummary => "Device-OnePage-Summary", ReportMode.Advanced => "Device-Health-Report", _ => "Device-Inventory-Report" }}_{time:yyyy-MM-dd_HH-mm}";
            report.Files.ReportId = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(name)))[..8];
            report.Files.BaseFileName = name;
            report.Files.OutputDirectory = folder;
            report.Files.PdfPath = Path.Combine(ReportArchiveService.GetPdfDirectory(folder), name + ".pdf");
            report.Files.HtmlPath = Path.Combine(ReportArchiveService.GetHtmlDirectory(folder), name + ".html");
            report.Files.JsonPath = Path.Combine(ReportArchiveService.GetArchiveDirectory(folder), name + ".json");
            report.Files.CsvPath = Path.Combine(ReportArchiveService.GetArchiveDirectory(folder), name + ".csv");
            File.Copy(Path.Combine(Examples, "CORP-LT-07_OnePage-Summary_EN.pdf"), report.Files.PdfPath, overwrite: true);
            File.Copy(Path.Combine(Examples, "CORP-LT-07_OnePage-Summary_EN.html"), report.Files.HtmlPath, overwrite: true);
            File.WriteAllText(report.Files.CsvPath, "Demo");
            new JsonReportGenerator().Generate(report, loc, report.Files.JsonPath);
            archive.RegisterReport(folder, report);
        }

        return folder;
    }

    public static FullDeviceReport Load(string device, ReportMode mode, DateTimeOffset time, bool problems, ILocalizer loc)
    {
        FullDeviceReport report = ReportDiffService.TryLoadJsonReport(Path.Combine(Examples, "CORP-LT-07_Advanced-Health-Audit_EN.json"))
            ?? throw new InvalidOperationException("The synthetic sample could not be loaded.");
        report.Mode = mode;
        report.LanguageCode = loc.LanguageCode;
        report.GeneratedAt = time;
        report.ComputerName = device;
        report.Core.ComputerName = device;
        if (problems)
        {
            report.Core.Security.BitLockerProtected = false;
            report.Core.Security.BitLockerText = loc.Get("common.bitlockerSuspended");
            report.Telemetry!.PendingReboot = true;
            report.Telemetry.PendingRebootReasons = ["Windows Update"];
            report.Telemetry.PendingRebootInfo = new PendingRebootDetail { IsRebootPending = true, WindowsUpdate = true, Reasons = ["Windows Update"] };
            report.Telemetry.KernelPowerOrBugCheckCount = 2;
        }

        report.Health = mode == ReportMode.Advanced ? new HealthEvaluator().Evaluate(report.Core, report.Telemetry!, isAdministrator: true, loc) : null;
        return report;
    }

    /// <summary>A finished report as it is shown right after it was made.</summary>
    public static FullDeviceReport Result(MainViewModel model, string language)
    {
        FullDeviceReport report = Load("CORP-LT-07", ReportMode.Advanced, DateTimeOffset.Now, true, new JsonLocalizer(language));
        ReportArchiveEntry entry = model.Reports[0].Entry;
        report.Files.ReportId = entry.Id;
        report.Files.OutputDirectory = model.OutputDirectory;
        report.Files.PdfPath = entry.PdfPath;
        report.Files.HtmlPath = entry.HtmlPath;
        report.Files.JsonPath = entry.JsonPath;
        report.IsAdministrator = false;
        return report;
    }

    private static string Examples { get; } = Path.Combine(Root(), "examples");

    public static string Root()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Directory.Build.props"))) folder = folder.Parent;
        return folder?.FullName ?? throw new InvalidOperationException("Repository root (Directory.Build.props) not found.");
    }
}
