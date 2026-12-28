using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using ITDeviceReporting.DataCollection;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.App;

/// <summary>The only place that hands a local file or folder to Windows. Callers validate the path first.</summary>
internal static class ShellLauncher
{
    private static readonly string Explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    /// <summary>Opens a file with its default program, or a folder in Explorer.</summary>
    /// <remarks>
    /// When an administrator password was typed on the computer of another person, Explorer opens the file: it runs for
    /// the person signed in, so the programs and accounts of that person are used and not those of the administrator.
    /// </remarks>
    public static bool Open(string path)
    {
        string full = Path.GetFullPath(path);
        bool forPerson = SessionUser.Current.IsOtherAccount && !ElevationHelper.IsHiddenFromSessionUser(full);
        return Start(forPerson
            ? new ProcessStartInfo { FileName = Explorer, Arguments = $"\"{full}\"", UseShellExecute = false }
            : new ProcessStartInfo { FileName = full, UseShellExecute = true });
    }

    /// <summary>Opens a folder, or says where it is when it belongs to an administrator and Explorer may not show it.</summary>
    public static bool OpenFolder(DependencyObject owner, ILocalizer localizer, string path)
    {
        if (!ElevationHelper.IsHiddenFromSessionUser(path)) return Open(path);
        AppDialog.Inform(owner, localizer, localizer.Get("folder.otherAccountTitle"), localizer.Format("folder.otherAccount", Path.GetFullPath(path)));
        return true;
    }

    /// <summary>Opens a new mail in the mail program of the person signed in. Nothing is sent.</summary>
    public static bool OpenMailDraft(string subject, string body)
    {
        string draft = ExternalLinkGuard.MailDraft(subject, body);
        return Start(SessionUser.Current.IsOtherAccount
            ? new ProcessStartInfo { FileName = Explorer, Arguments = $"\"{draft}\"", UseShellExecute = false }
            : new ProcessStartInfo { FileName = draft, UseShellExecute = true });
    }

    /// <summary>Opens Explorer with the file selected. The full path keeps a file called explorer.exe next to the app from being started.</summary>
    public static bool ShowInFolder(string filePath) =>
        Start(new ProcessStartInfo
        {
            FileName = Explorer,
            Arguments = $"/select,\"{Path.GetFullPath(filePath)}\"",
            UseShellExecute = false,
        });

    private static bool Start(ProcessStartInfo info)
    {
        try
        {
            using Process? p = Process.Start(info);
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            App.Logger.Error("AppLifecycle", "Windows could not open a file or folder.", ex);
            return false;
        }
    }
}
