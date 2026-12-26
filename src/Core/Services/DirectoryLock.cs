using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace ITDeviceReporting.Core.Services;

/// <summary>Lets only one running copy of the program change the shared files of a folder at a time.</summary>
internal static class DirectoryLock
{
    private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(10);

    public static T Run<T>(string scope, string directory, Func<T> action)
    {
        string normalized = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToUpperInvariant();
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..16];

        using Mutex mutex = Open($"Local\\ITDeviceReporting_{scope}_{hash}");
        bool acquired = false;
        try
        {
            try
            {
                acquired = mutex.WaitOne(MaxWait);
            }
            catch (AbandonedMutexException)
            {
                acquired = true;
            }

            if (!acquired)
            {
                throw new TimeoutException("Timed out waiting for exclusive access to the folder.");
            }

            return action();
        }
        finally
        {
            if (acquired)
            {
                try { mutex.ReleaseMutex(); } catch { /* ignore */ }
            }
        }
    }

    /// <summary>
    /// A copy started as administrator creates a mutex that a normal copy may not open. It exists only while that copy is
    /// writing, so waiting for it to disappear is the same as waiting for the lock.
    /// </summary>
    private static Mutex Open(string name)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                return new Mutex(initiallyOwned: false, name);
            }
            catch (UnauthorizedAccessException ex)
            {
                if (waited.Elapsed > MaxWait) throw new TimeoutException("Timed out waiting for exclusive access to the folder.", ex);
                Thread.Sleep(50);
            }
        }
    }
}
