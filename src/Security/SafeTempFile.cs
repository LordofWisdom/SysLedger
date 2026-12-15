namespace ITDeviceReporting.Security;

/// <summary>
/// Manages a securely named temporary file that is automatically removed on disposal,
/// and provides startup cleanup for stale crash remnants in %TEMP%.
/// </summary>
public sealed class SafeTempFile : IDisposable
{
    public string FilePath { get; }
    private bool _disposed;

    public SafeTempFile(string extension = ".tmp")
    {
        string safeExt = PathSecurity.SanitizeFileSegment(extension.TrimStart('.'), "tmp");
        string tempDir = Path.Combine(Path.GetTempPath(), "ITDeviceReporting");
        Directory.CreateDirectory(tempDir);
        FilePath = Path.Combine(tempDir, $"itr_{Guid.NewGuid():N}.{safeExt}");
    }

    /// <summary>
    /// Removes stale temporary HTML and PDF browser profile remnants left behind by unexpected process termination.
    /// </summary>
    public static void CleanupStaleTempFiles(TimeSpan? maxAge = null)
    {
        TimeSpan threshold = maxAge ?? TimeSpan.FromHours(1);
        DateTime cutoffUtc = DateTime.UtcNow - threshold;

        try
        {
            string appTempDir = Path.Combine(Path.GetTempPath(), "ITDeviceReporting");
            if (Directory.Exists(appTempDir))
            {
                foreach (string file in Directory.EnumerateFiles(appTempDir, "itr_*"))
                {
                    try
                    {
                        if (File.GetLastWriteTimeUtc(file) < cutoffUtc) File.Delete(file);
                    }
                    catch { /* ignore locked active files */ }
                }
            }

            foreach (string dir in Directory.EnumerateDirectories(Path.GetTempPath(), "ITR_PdfProfile_*"))
            {
                try
                {
                    if (Directory.GetLastWriteTimeUtc(dir) < cutoffUtc) Directory.Delete(dir, recursive: true);
                }
                catch { /* ignore locked active profiles */ }
            }

            // Clean up stale fallback WebView2 session profiles older than 24 hours to prevent unbounded disk growth
            string webViewSessionRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ITDeviceReporting",
                "WebView2-Session");
            if (Directory.Exists(webViewSessionRoot))
            {
                DateTime sessionCutoffUtc = DateTime.UtcNow - TimeSpan.FromHours(24);
                foreach (string sessionDir in Directory.EnumerateDirectories(webViewSessionRoot, "p-*"))
                {
                    try
                    {
                        if (Directory.GetLastWriteTimeUtc(sessionDir) < sessionCutoffUtc)
                        {
                            Directory.Delete(sessionDir, recursive: true);
                        }
                    }
                    catch { /* ignore active session profile */ }
                }
            }
        }
        catch
        {
            // Startup temp cleanup is strictly best-effort
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            if (File.Exists(FilePath))
            {
                File.Delete(FilePath);
            }
        }
        catch
        {
            // Best-effort cleanup; never crash application shutdown.
        }
    }
}
