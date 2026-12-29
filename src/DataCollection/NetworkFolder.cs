using System.Runtime.InteropServices;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.DataCollection;

/// <summary>
/// Folders on a server: redirected Documents and home drives of a domain. Away from the company network Windows waits up
/// to a minute before it says that such a folder is gone, and an elevated program does not see the drive letters.
/// </summary>
public static class NetworkFolder
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(4);

    public static bool IsOnNetwork(string path)
    {
        if (path.StartsWith(@"\\", StringComparison.Ordinal)) return !path.StartsWith(@"\\?\", StringComparison.Ordinal) && !path.StartsWith(@"\\.\", StringComparison.Ordinal);
        try
        {
            return Path.GetPathRoot(path) is { Length: > 0 } root && new DriveInfo(root).DriveType == DriveType.Network;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Checks that the folder accepts files. A server that does not answer in time counts as not reachable.</summary>
    /// <exception cref="IOException">The folder cannot be reached.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder does not accept files.</exception>
    public static string Validate(string folder) => Ask(folder, () => PathSecurity.ValidateOutputDirectory(folder));

    public static bool Exists(string folder)
    {
        try
        {
            return Ask(folder, () => Directory.Exists(folder));
        }
        catch (IOException)
        {
            return false;
        }
    }

    internal static T Ask<T>(string folder, Func<T> question) => IsOnNetwork(folder) ? AskInTime(question, Patience) : question();

    /// <summary>The abandoned question ends by itself when Windows gives up.</summary>
    internal static T AskInTime<T>(Func<T> question, TimeSpan patience)
    {
        Task<T> answer = Task.Factory.StartNew(question, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        if (((IAsyncResult)answer).AsyncWaitHandle.WaitOne(patience)) return answer.GetAwaiter().GetResult();
        _ = answer.ContinueWith(late => late.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        throw new IOException("The server of the folder does not answer.");
    }

    /// <summary>H:\Reports as \\server\share\Reports, which an elevated program can open. Other paths stay as they are.</summary>
    public static string WithoutDriveLetter(string path)
    {
        if (path.Length < 3 || path[1] != ':' || !IsOnNetwork(path)) return path;
        char[] share = new char[1024];
        int length = share.Length;
        string found = WNetGetConnectionW(path[..2], share, ref length) == 0 ? new string(share).Split('\0')[0] : string.Empty;
        return found.Length > 0 ? Join(found, path) : path;
    }

    internal static string Join(string share, string path)
    {
        string below = path[2..].TrimStart('\\', '/');
        return below.Length == 0 ? share : $@"{share.TrimEnd('\\')}\{below}";
    }

    [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
    private static extern int WNetGetConnectionW(string localName, [Out] char[] remoteName, ref int length);
}
