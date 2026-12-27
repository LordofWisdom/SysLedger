using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.Core.Services;

/// <summary>
/// What a run without a window did, for scripts and agents (--result). The program has no console, so without this file
/// a caller only gets the exit code. Paths are relative to the output folder and error texts are left out: both can
/// contain a user name.
/// </summary>
public sealed class RunResult
{
    public const string SchemaName = "sysledger.run-result.v1";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public string Schema { get; init; } = SchemaName;
    public string AppVersion { get; init; } = AppInfo.Version;
    public DateTimeOffset FinishedAt { get; init; } = DateTimeOffset.Now;
    public string Action { get; init; } = "report";
    public bool Succeeded { get; init; }
    public int ExitCode => Succeeded ? RunExitCode.Success : FailureCode;
    private int FailureCode { get; init; } = RunExitCode.Failed;

    /// <summary>Kind of failure, for example UnauthorizedAccessException. The details are in the log of the application.</summary>
    public string? Error { get; init; }
    public ReportMode? Mode { get; init; }
    public string? ReportId { get; init; }
    public bool? Masked { get; init; }
    public bool? Elevated { get; init; }
    public int? DeviceCount { get; init; }

    /// <summary>Values that could not be read, or saved reports that were skipped by an export.</summary>
    public int WarningCount { get; init; }

    /// <summary>Arguments that were not understood. The run continued with the default for them.</summary>
    public IReadOnlyList<string> IgnoredArguments { get; init; } = [];
    public IReadOnlyList<RunResultFile> Files { get; init; } = [];

    public static RunResult ForReport(FullDeviceReport report, IReadOnlyList<string> ignoredArguments)
    {
        ArgumentNullException.ThrowIfNull(report);
        ReportOutputFiles files = report.Files;
        return new RunResult
        {
            Succeeded = true,
            Mode = report.Mode,
            ReportId = files.ReportId,
            Masked = report.IsMasked,
            Elevated = report.IsAdministrator,
            WarningCount = report.Warnings.Count,
            IgnoredArguments = ignoredArguments,
            Files = Relative(files.OutputDirectory, files.PdfPath, files.HtmlPath, files.DocxPath, files.CsvPath, files.JsonPath),
        };
    }

    public static RunResult Failed(string action, Exception error, IReadOnlyList<string> ignoredArguments)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new RunResult { Action = action, Error = error.GetType().Name, FailureCode = RunExitCode.For(error), IgnoredArguments = ignoredArguments };
    }

    public static IReadOnlyList<RunResultFile> Relative(string folder, params string[] paths) =>
        paths.Where(path => !string.IsNullOrWhiteSpace(path) && File.Exists(path))
            .Select(path => new RunResultFile(Path.GetExtension(path).TrimStart('.').ToUpperInvariant(), Path.GetRelativePath(folder, path).Replace('\\', '/')))
            .ToList();

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>
    /// Checks the path of --result before the run. An existing file is replaced only when it is an earlier result, so a
    /// typing error cannot destroy another file.
    /// </summary>
    public static string ValidatePath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string full = Path.GetFullPath(path.Trim());
        if (!Path.GetExtension(full).Equals(".json", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The result file must end with .json.", nameof(path));
        }

        string folder = Path.GetDirectoryName(full) ?? throw new ArgumentException("The result file needs a folder.", nameof(path));
        PathSecurity.ValidateOutputDirectory(folder);
        if (File.Exists(full) && (PathSecurity.IsSymlinkOrJunction(full) || !IsEarlierResult(full)))
        {
            throw new IOException("The result file exists and was not written by SysLedger.");
        }

        return full;
    }

    public void Write(string validatedPath) =>
        PathSecurity.AtomicWriteAllText(validatedPath, ToJson(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

    private static bool IsEarlierResult(string path)
    {
        try
        {
            if (new FileInfo(path).Length > 1024 * 1024) return false;
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty(nameof(Schema), out JsonElement schema) &&
                schema.ValueKind == JsonValueKind.String && schema.GetString() == SchemaName;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

/// <summary>Exit codes of a run without a window (docs/AUTOMATION.md). A script may rely on them: add codes, never change one.</summary>
public static class RunExitCode
{
    public const int Success = 0;
    public const int Failed = 1;

    /// <summary>A path in the arguments cannot be used. The same call fails again.</summary>
    public const int InvalidArgument = 2;

    /// <summary>A folder or file could not be read or written: no permission, disk full, or open in another program.</summary>
    public const int FileAccess = 3;

    public static int For(Exception error) => error switch
    {
        InvalidRunArgumentException or DirectoryNotFoundException => InvalidArgument,
        UnauthorizedAccessException or IOException => FileAccess,
        _ => Failed,
    };
}

/// <summary>A start argument that cannot be used. Its message is written to the log only.</summary>
public sealed class InvalidRunArgumentException : Exception
{
    public InvalidRunArgumentException()
    {
    }

    public InvalidRunArgumentException(string message) : base(message)
    {
    }

    public InvalidRunArgumentException(string message, Exception innerException) : base(message, innerException)
    {
    }

    /// <summary>Checks a path of the command line and reports a path that can never work as an invalid argument.</summary>
    public static string CheckPath(Func<string> check)
    {
        ArgumentNullException.ThrowIfNull(check);
        try
        {
            return check();
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new InvalidRunArgumentException(ex.Message, ex);
        }
    }
}

/// <summary>One file of a run: PDF, HTML, DOCX, CSV or JSON, with its path below the output folder.</summary>
public sealed record RunResultFile(string Format, string Path);
