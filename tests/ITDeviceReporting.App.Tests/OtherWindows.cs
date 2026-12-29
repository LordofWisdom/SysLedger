using System.Reflection;
using System.Windows;
using ITDeviceReporting.App;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.App.Tests;

/// <summary>The windows that open from the main window, with synthetic contents.</summary>
internal static class OtherWindows
{
    public static readonly string[] Names = ["settings", "handover", "share", "compare", "about", "language", "rename", "inventory", "update", "question", "warning"];

    public static Window Create(string name, ILocalizer loc, string archive)
    {
        List<ReportArchiveEntry> entries = new ReportArchiveService().LoadIndex(archive).Reports;
        return name switch
        {
            "settings" => new SettingsWindow(loc, @"C:\Reports", AppTheme.Light, includeDocx: true, includeInstalledSoftware: true, developerModeEnabled: true),
            "handover" => new HandoverFormWindow(loc, new UserPreferences { LanguageCode = loc.LanguageCode }, SampleReports.Load("CORP-LT-07", ReportMode.Advanced, DateTimeOffset.Now, true, loc), archive),
            "share" => new ShareReportWindow(loc, entries[0], archive),
            "compare" => new ReportDiffWindow(loc, entries[0], entries),
            "about" => new AboutWindow(loc),
            "language" => new LanguageWindow(loc),
            "rename" => new RenameReportDialog(loc, "CORP-LT-07"),
            "inventory" => new InventoryExportDialog(loc, 3),
            "update" => new UpdateDialog(loc, new UpdateCheckResult { Succeeded = true, IsUpdateAvailable = true, CurrentVersion = "0.9.6", LatestVersion = "0.9.7", PublishedAt = DateTimeOffset.Now, ReleaseNotes = "Demo\n- One\n- Two" }),
            "question" => Dialog(loc.Get("center.renameTitle"), loc.Get("home.subtitle"), DialogKind.Info, loc.Get("dialog.ok"), loc.Get("dialog.cancel"), dangerous: false),
            "warning" => Dialog(loc.Get("center.renameTitle"), loc.Get("home.subtitle"), DialogKind.Danger, loc.Get("center.deleteConfirmAction"), loc.Get("dialog.cancel"), dangerous: true),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
        };
    }

    // The message window only opens as a question that waits for its answer, so a test builds it by itself
    private static AppDialog Dialog(string title, string message, DialogKind kind, string action, string cancel, bool dangerous)
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var dialog = (AppDialog)typeof(AppDialog).GetConstructors(Hidden).Single().Invoke([title, message, kind]);
        typeof(AppDialog).GetMethod("SetButtons", Hidden)!.Invoke(dialog, [action, cancel, dangerous]);
        return dialog;
    }
}
