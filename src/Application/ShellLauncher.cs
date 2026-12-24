using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace ITDeviceReporting.App;

/// <summary>The only place that hands a local file or folder to Windows. Callers validate the path first.</summary>
internal static class ShellLauncher
{
    /// <summary>Opens a file with its default program, or a folder in Explorer.</summary>
    public static bool Open(string path) =>
        Start(new ProcessStartInfo { FileName = Path.GetFullPath(path), UseShellExecute = true });

    /// <summary>Opens Explorer with the file selected. The full path keeps a file called explorer.exe next to the app from being started.</summary>
    public static bool ShowInFolder(string filePath) =>
        Start(new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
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
