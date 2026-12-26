using System.Security.Cryptography;
using System.Text;

namespace ITDeviceReporting.Core.Services;

/// <summary>Lets only one running copy of the program change the shared files of a folder at a time.</summary>
internal static class DirectoryLock
{
    public static T Run<T>(string scope, string directory, Func<T> action)
    {
        string normalized = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToUpperInvariant();
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..16];

        using var mutex = new Mutex(initiallyOwned: false, name: $"Local\\ITDeviceReporting_{scope}_{hash}");
        bool acquired = false;
        try
        {
            try
            {
                acquired = mutex.WaitOne(TimeSpan.FromSeconds(10));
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
}
