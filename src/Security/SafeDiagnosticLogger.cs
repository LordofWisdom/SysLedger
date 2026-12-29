using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ITDeviceReporting.Security;

public sealed class DiagnosticLogEvent
{
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
    public string Level { get; init; } = "INFO";
    public string Module { get; init; } = string.Empty;
    public string EventId { get; init; } = string.Empty;
    public string ErrorCode { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public string ExceptionType { get; init; } = string.Empty;
    public string ExceptionMessage { get; init; } = string.Empty;
    public string StackTrace { get; init; } = string.Empty;
    public string OperationContext { get; init; } = string.Empty;
    public string CorrelationId { get; init; } = string.Empty;
}

public sealed class DiagnosticMetricRecord
{
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
    public string Operation { get; init; } = string.Empty;
    public long DurationMs { get; init; }
    public bool Succeeded { get; init; } = true;
    public string Context { get; init; } = string.Empty;
    public string CorrelationId { get; init; } = string.Empty;
}

public sealed class DiagnosticWmiRecord
{
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
    public string Namespace { get; init; } = string.Empty;
    public string Query { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public string FieldName { get; init; } = string.Empty;
    public bool Succeeded { get; init; }
    public long DurationMs { get; init; }
    public int RowCount { get; init; }
    public string ErrorCode { get; init; } = string.Empty;
    public string ErrorMessage { get; init; } = string.Empty;
    public string CorrelationId { get; init; } = string.Empty;
}

public sealed class DiagnosticSnapshot
{
    public string SessionCorrelationId { get; init; } = string.Empty;
    public DateTimeOffset CapturedAt { get; init; } = DateTimeOffset.Now;
    public List<DiagnosticLogEvent> Events { get; init; } = [];
    public List<DiagnosticMetricRecord> Metrics { get; init; } = [];
    public List<DiagnosticWmiRecord> WmiQueries { get; init; } = [];
}

/// <summary>
/// Lightweight, privacy-safe, size-bounded structured diagnostic logger.
/// Supports text logs (app.log), structured JSONL event logs (app.events.jsonl),
/// performance metrics, WMI/CIM telemetry, correlation IDs, log rotation, and secret/path redaction.
/// Never throws on I/O failure.
/// </summary>
public sealed partial class SafeDiagnosticLogger
{
    private const long MaxFileBytes = 512 * 1024;       // 512 KB per app.log
    private const long MaxEventsFileBytes = 1024 * 1024; // 1 MB per app.events.jsonl
    private const int MaxBackupFiles = 2;
    private const int MaxInMemoryEvents = 600;
    private const int MaxInMemoryMetrics = 250;
    private const int MaxInMemoryWmi = 350;

    private static readonly JsonSerializerOptions CompactJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    private readonly string _logDirectory;
    private readonly string _logFilePath;
    private readonly string _eventsFilePath;
    private readonly object _sync = new();
    private readonly Queue<DiagnosticLogEvent> _events = new();
    private readonly Queue<DiagnosticMetricRecord> _metrics = new();
    private readonly Queue<DiagnosticWmiRecord> _wmiRecords = new();

    public SafeDiagnosticLogger(string? customDirectory = null)
    {
        _logDirectory = !string.IsNullOrWhiteSpace(customDirectory)
            ? customDirectory
            : Path.Combine(UserDataFolder.Root, "logs");

        _logFilePath = Path.Combine(_logDirectory, "app.log");
        _eventsFilePath = Path.Combine(_logDirectory, "app.events.jsonl");
        SessionCorrelationId = Guid.NewGuid().ToString("N")[..12];
    }

    public string LogDirectory => _logDirectory;
    public string LogFilePath => _logFilePath;
    public string EventsFilePath => _eventsFilePath;
    public string SessionCorrelationId { get; }
    public bool DebugLoggingEnabled { get; set; }

    public static string NewCorrelationId() => Guid.NewGuid().ToString("N")[..12];

    public void Debug(string category, string message, string? eventId = null, string? context = null, string? correlationId = null)
    {
        if (!DebugLoggingEnabled) return;
        WriteStructuredEntry("DEBUG", category, message, ex: null, eventId: eventId ?? "DBG", context: context, correlationId: correlationId);
    }

    public void Info(string category, string message) =>
        WriteStructuredEntry("INFO", category, message, ex: null, eventId: "INF", context: null, correlationId: null);

    public void Info(string category, string message, string? eventId, string? context = null, string? correlationId = null) =>
        WriteStructuredEntry("INFO", category, message, ex: null, eventId: eventId ?? "INF", context: context, correlationId: correlationId);

    public void Warning(string category, string message) =>
        WriteStructuredEntry("WARN", category, message, ex: null, eventId: "WRN", context: null, correlationId: null);

    public void Warning(string category, string message, string? eventId, string? context = null, string? correlationId = null) =>
        WriteStructuredEntry("WARN", category, message, ex: null, eventId: eventId ?? "WRN", context: context, correlationId: correlationId);

    public void Error(string category, string message, Exception? ex = null) =>
        WriteStructuredEntry("ERROR", category, message, ex: ex, eventId: "ERR", context: null, correlationId: null);

    public void Error(string category, string message, Exception? ex, string? eventId, string? context = null, string? correlationId = null) =>
        WriteStructuredEntry("ERROR", category, message, ex: ex, eventId: eventId ?? "ERR", context: context, correlationId: correlationId);

    public void RecordMetric(string operation, long durationMs, bool succeeded = true, string? context = null, string? correlationId = null)
    {
        var rec = new DiagnosticMetricRecord
        {
            Timestamp = DateTimeOffset.Now,
            Operation = SanitizeText(operation),
            DurationMs = Math.Max(0, durationMs),
            Succeeded = succeeded,
            Context = SanitizeText(context),
            CorrelationId = string.IsNullOrWhiteSpace(correlationId) ? SessionCorrelationId : correlationId
        };

        lock (_sync)
        {
            if (_metrics.Count >= MaxInMemoryMetrics) _metrics.Dequeue();
            _metrics.Enqueue(rec);
        }

        if (DebugLoggingEnabled)
        {
            WriteStructuredEntry("DEBUG", "Performance", $"{rec.Operation} completed in {rec.DurationMs} ms (Succeeded={rec.Succeeded})",
                ex: null, eventId: "PERF_METRIC", context: rec.Context, correlationId: rec.CorrelationId);
        }
    }

    public void RecordWmiQuery(
        string wmiNamespace,
        string query,
        string category,
        string fieldName,
        bool succeeded,
        long durationMs,
        int rowCount,
        string? errorCode = null,
        string? errorMessage = null,
        string? correlationId = null)
    {
        var rec = new DiagnosticWmiRecord
        {
            Timestamp = DateTimeOffset.Now,
            Namespace = SanitizeText(wmiNamespace),
            Query = SanitizeText(query),
            Category = SanitizeText(category),
            FieldName = SanitizeText(fieldName),
            Succeeded = succeeded,
            DurationMs = Math.Max(0, durationMs),
            RowCount = rowCount,
            ErrorCode = SanitizeText(errorCode),
            ErrorMessage = SanitizeText(errorMessage),
            CorrelationId = string.IsNullOrWhiteSpace(correlationId) ? SessionCorrelationId : correlationId
        };

        lock (_sync)
        {
            if (_wmiRecords.Count >= MaxInMemoryWmi) _wmiRecords.Dequeue();
            _wmiRecords.Enqueue(rec);
        }

        if (!succeeded)
        {
            WriteStructuredEntry(
                "WARN",
                "WmiClient",
                $"WMI query failed [{rec.Namespace}] {rec.Category}/{rec.FieldName}: {rec.ErrorMessage}",
                ex: null,
                eventId: "WMI_QUERY_ERR",
                context: rec.Namespace,
                correlationId: rec.CorrelationId,
                explicitErrorCode: rec.ErrorCode);
        }
    }

    public DiagnosticSnapshot GetSnapshot()
    {
        lock (_sync)
        {
            return new DiagnosticSnapshot
            {
                SessionCorrelationId = SessionCorrelationId,
                CapturedAt = DateTimeOffset.Now,
                Events = _events.ToList(),
                Metrics = _metrics.ToList(),
                WmiQueries = _wmiRecords.ToList()
            };
        }
    }

    public string ReadRecentLogText(int maxBytes = 128 * 1024)
    {
        try
        {
            lock (_sync)
            {
                if (!File.Exists(_logFilePath)) return string.Empty;
                byte[] bytes = File.ReadAllBytes(_logFilePath);
                if (bytes.Length <= maxBytes)
                {
                    return SanitizeMultilineLog(Encoding.UTF8.GetString(bytes));
                }
                string tail = Encoding.UTF8.GetString(bytes, bytes.Length - maxBytes, maxBytes);
                return "... [truncated older entries] ..." + Environment.NewLine + SanitizeMultilineLog(tail);
            }
        }
        catch
        {
            return string.Empty;
        }
    }

    public static string SanitizeText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;

        string cleaned = text
            .Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal)
            .Replace("\t", " ", StringComparison.Ordinal)
            .Trim();

        cleaned = RedactSecretsAndPaths(cleaned);
        return cleaned.Length > 800 ? cleaned[..800] + "..." : cleaned;
    }

    public static string SanitizeStackTrace(string? stackTrace)
    {
        if (string.IsNullOrWhiteSpace(stackTrace)) return string.Empty;
        string[] lines = stackTrace.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        var safeLines = new List<string>(Math.Min(lines.Length, 25));
        foreach (string line in lines.Take(25))
        {
            safeLines.Add(RedactSecretsAndPaths(line.Trim()));
        }
        return string.Join(Environment.NewLine, safeLines);
    }

    public static string SanitizeMultilineLog(string? content)
    {
        if (string.IsNullOrWhiteSpace(content)) return string.Empty;
        string[] lines = content.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        var sb = new StringBuilder(content.Length);
        foreach (string line in lines)
        {
            sb.AppendLine(RedactSecretsAndPaths(line));
        }
        return sb.ToString();
    }

    private static string RedactSecretsAndPaths(string input)
    {
        string cleaned = input;

        // Redact local user profile path so logs never leak account usernames
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(userProfile))
        {
            cleaned = cleaned.Replace(userProfile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        }

        cleaned = GenericUserPathRegex().Replace(cleaned, "$1%USERNAME%");

        string userName = Environment.UserName;
        if (!string.IsNullOrWhiteSpace(userName) && userName.Length >= 3)
        {
            cleaned = cleaned.Replace($"\\{userName}", "\\%USERNAME%", StringComparison.OrdinalIgnoreCase);
        }

        // Redact common secrets, bearer tokens, API keys, passwords, and GitHub/cloud tokens
        cleaned = BearerTokenRegex().Replace(cleaned, "Bearer [REDACTED]");
        cleaned = KnownTokenPrefixRegex().Replace(cleaned, "[REDACTED_TOKEN]");
        cleaned = KeyValueSecretRegex().Replace(cleaned, "$1=[REDACTED]");

        return cleaned;
    }

    private void WriteStructuredEntry(
        string level,
        string category,
        string message,
        Exception? ex,
        string eventId,
        string? context,
        string? correlationId,
        string? explicitErrorCode = null)
    {
        string corrId = string.IsNullOrWhiteSpace(correlationId) ? SessionCorrelationId : correlationId;
        string safeCat = SanitizeText(category);
        string safeMsg = SanitizeText(message);
        string errCode = !string.IsNullOrWhiteSpace(explicitErrorCode)
            ? SanitizeText(explicitErrorCode)
            : (ex is not null ? $"0x{ex.HResult:X8}" : string.Empty);

        var ev = new DiagnosticLogEvent
        {
            Timestamp = DateTimeOffset.Now,
            Level = level,
            Module = safeCat,
            EventId = SanitizeText(eventId),
            ErrorCode = errCode,
            Message = safeMsg,
            ExceptionType = ex?.GetType().FullName ?? string.Empty,
            ExceptionMessage = ex is not null ? SanitizeText(ex.Message) : string.Empty,
            StackTrace = ex is not null ? SanitizeStackTrace(ex.StackTrace) : string.Empty,
            OperationContext = SanitizeText(context),
            CorrelationId = corrId
        };

        try
        {
            lock (_sync)
            {
                if (_events.Count >= MaxInMemoryEvents) _events.Dequeue();
                _events.Enqueue(ev);

                if (!Directory.Exists(_logDirectory))
                {
                    Directory.CreateDirectory(_logDirectory);
                }

                RotateIfNeeded(_logFilePath, MaxFileBytes, "app", ".log");
                RotateIfNeeded(_eventsFilePath, MaxEventsFileBytes, "app.events", ".jsonl");

                string textDetail = ex is null
                    ? safeMsg
                    : $"{safeMsg} | Exception={ex.GetType().Name} ({errCode}): {ev.ExceptionMessage}";
                string textLine = $"{ev.Timestamp.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)} [{level}] [{safeCat}] [{ev.EventId}] [corr={corrId}] {textDetail}{Environment.NewLine}";
                File.AppendAllText(_logFilePath, textLine, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

                string jsonLine = JsonSerializer.Serialize(ev, CompactJson) + Environment.NewLine;
                File.AppendAllText(_eventsFilePath, jsonLine, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
        }
        catch
        {
            // Logging must never crash or block the application
        }
    }

    private static void RotateIfNeeded(string path, long maxBytes, string baseName, string ext)
    {
        if (!File.Exists(path)) return;
        var info = new FileInfo(path);
        if (info.Length < maxBytes) return;

        string dir = info.DirectoryName ?? ".";
        string oldest = Path.Combine(dir, $"{baseName}.{MaxBackupFiles}{ext}");
        if (File.Exists(oldest)) File.Delete(oldest);

        for (int i = MaxBackupFiles - 1; i >= 1; i--)
        {
            string src = Path.Combine(dir, $"{baseName}.{i}{ext}");
            string dst = Path.Combine(dir, $"{baseName}.{i + 1}{ext}");
            if (File.Exists(src)) File.Move(src, dst, overwrite: true);
        }

        File.Move(path, Path.Combine(dir, $"{baseName}.1{ext}"), overwrite: true);
    }

    [GeneratedRegex(@"((?:[A-Za-z]:[\\/]+|\\)Users[\\/]+)[^\\/:*?""<>|\r\n]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GenericUserPathRegex();

    [GeneratedRegex(@"Bearer\s+[A-Za-z0-9\-._~+/]+=*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BearerTokenRegex();

    [GeneratedRegex(@"\b(?:ghp|gho|ghu|ghs|ghr|github_pat|sk|AIza)[A-Za-z0-9_\-]{12,}\b")]
    private static partial Regex KnownTokenPrefixRegex();

    [GeneratedRegex(@"\b(password|passwd|pwd|secret|api[_-]?key|access[_-]?token|refresh[_-]?token|client[_-]?secret|authorization)\s*[:=]\s*[^\s;,&""']+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KeyValueSecretRegex();
}
