using System.Text;

namespace ITDeviceReporting.Security;

/// <summary>
/// Lightweight, privacy-safe, size-bounded diagnostic logger for troubleshooting unexpected failures.
/// Redacts user profile paths, neutralizes log-forging line breaks, and never throws on I/O failure.
/// </summary>
public sealed class SafeDiagnosticLogger
{
    private const long MaxFileBytes = 512 * 1024; // 512 KB per file
    private const int MaxBackupFiles = 2;         // app.log + app.1.log + app.2.log

    private readonly string _logFilePath;
    private readonly object _sync = new();

    public SafeDiagnosticLogger(string? customDirectory = null)
    {
        string baseDir = !string.IsNullOrWhiteSpace(customDirectory)
            ? customDirectory
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ITDeviceReporting",
                "logs");

        _logFilePath = Path.Combine(baseDir, "app.log");
    }

    public string LogFilePath => _logFilePath;

    public void Info(string category, string message) => WriteEntry("INFO", category, message);

    public void Warning(string category, string message) => WriteEntry("WARN", category, message);

    public void Error(string category, string message, Exception? ex = null)
    {
        string detail = ex is null
            ? message
            : $"{message} | Exception={ex.GetType().Name}: {SanitizeText(ex.Message)}";
        WriteEntry("ERROR", category, detail);
    }

    public static string SanitizeText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;

        string cleaned = text
            .Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal)
            .Replace("\t", " ", StringComparison.Ordinal)
            .Trim();

        // Redact local user profile path so logs do not leak account usernames
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(userProfile))
        {
            cleaned = cleaned.Replace(userProfile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        }

        string userName = Environment.UserName;
        if (!string.IsNullOrWhiteSpace(userName) && userName.Length >= 3)
        {
            cleaned = cleaned.Replace($"\\{userName}", "\\%USERNAME%", StringComparison.OrdinalIgnoreCase);
        }

        return cleaned.Length > 800 ? cleaned[..800] + "..." : cleaned;
    }

    private void WriteEntry(string level, string category, string message)
    {
        try
        {
            lock (_sync)
            {
                string? dir = Path.GetDirectoryName(_logFilePath);
                if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                RotateIfNeeded();

                string safeCat = SanitizeText(category);
                string safeMsg = SanitizeText(message);
                string line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} [{level}] [{safeCat}] {safeMsg}{Environment.NewLine}";
                File.AppendAllText(_logFilePath, line, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
        }
        catch
        {
            // Logging must never crash or block the application
        }
    }

    private void RotateIfNeeded()
    {
        if (!File.Exists(_logFilePath)) return;
        var info = new FileInfo(_logFilePath);
        if (info.Length < MaxFileBytes) return;

        string dir = info.DirectoryName ?? ".";
        string oldest = Path.Combine(dir, $"app.{MaxBackupFiles}.log");
        if (File.Exists(oldest)) File.Delete(oldest);

        for (int i = MaxBackupFiles - 1; i >= 1; i--)
        {
            string src = Path.Combine(dir, $"app.{i}.log");
            string dst = Path.Combine(dir, $"app.{i + 1}.log");
            if (File.Exists(src)) File.Move(src, dst, overwrite: true);
        }

        File.Move(_logFilePath, Path.Combine(dir, "app.1.log"), overwrite: true);
    }
}
