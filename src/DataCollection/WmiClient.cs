using System.Collections.Concurrent;
using System.Diagnostics;
using System.Management;
using System.Security.Principal;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.DataCollection;

public sealed class WmiRow
{
    private readonly Dictionary<string, object?> _values = new(StringComparer.OrdinalIgnoreCase);

    public WmiRow(ManagementBaseObject obj)
    {
        foreach (PropertyData prop in obj.Properties)
        {
            _values[prop.Name] = prop.Value;
        }
    }

    public object? GetRaw(string name) => _values.TryGetValue(name, out object? v) ? v : null;

    public string GetString(string name)
    {
        object? v = GetRaw(name);
        return v?.ToString()?.Trim() ?? string.Empty;
    }

    public int? GetInt(string name)
    {
        object? v = GetRaw(name);
        if (v is null) return null;
        try { return Convert.ToInt32(v); } catch { return null; }
    }

    public long? GetLong(string name)
    {
        object? v = GetRaw(name);
        if (v is null) return null;
        try { return Convert.ToInt64(v); } catch { return null; }
    }

    public ulong? GetULong(string name)
    {
        object? v = GetRaw(name);
        if (v is null) return null;
        try { return Convert.ToUInt64(v); } catch { return null; }
    }

    public bool? GetBool(string name)
    {
        object? v = GetRaw(name);
        if (v is null) return null;
        try { return Convert.ToBoolean(v); } catch { return null; }
    }

    public DateTimeOffset? GetDmtfDate(string name)
    {
        string raw = GetString(name);
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            DateTime dt = ManagementDateTimeConverter.ToDateTime(raw);
            return new DateTimeOffset(dt);
        }
        catch
        {
            return null;
        }
    }
}

/// <summary>
/// Read-only, cached WMI/CIM query client. Prevents duplicate queries, isolates failures per query,
/// and optionally reports query timings and HResult error codes to SafeDiagnosticLogger.
/// </summary>
public sealed class WmiClient
{
    private readonly ConcurrentDictionary<string, List<WmiRow>> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly SafeDiagnosticLogger? _logger;

    public WmiClient(SafeDiagnosticLogger? logger = null)
    {
        _logger = logger;
    }

    public IReadOnlyList<WmiRow> Query(
        string wmiNamespace,
        string wqlQuery,
        string category,
        string fieldName,
        IList<CollectionWarning> warnings,
        bool recordWarningOnError = true)
    {
        string cacheKey = $"{wmiNamespace}|{wqlQuery}";
        if (_cache.TryGetValue(cacheKey, out List<WmiRow>? cached))
        {
            return cached;
        }

        var sw = Stopwatch.StartNew();
        var rows = new List<WmiRow>();
        bool succeeded = false;
        string? errCode = null;
        string? errMsg = null;
        try
        {
            var scope = new ManagementScope(wmiNamespace);
            scope.Options.Timeout = TimeSpan.FromSeconds(10);
            var query = new ObjectQuery(wqlQuery);
            var options = new System.Management.EnumerationOptions { ReturnImmediately = true, Rewindable = false, Timeout = TimeSpan.FromSeconds(10) };
            using var searcher = new ManagementObjectSearcher(scope, query, options);
            using ManagementObjectCollection results = searcher.Get();
            foreach (ManagementBaseObject obj in results)
            {
                using (obj)
                {
                    rows.Add(new WmiRow(obj));
                }
            }
            succeeded = true;
        }
        catch (Exception ex)
        {
            errCode = $"0x{ex.HResult:X8}";
            errMsg = ex.Message;
            if (recordWarningOnError)
            {
                warnings.Add(new CollectionWarning
                {
                    Category = category,
                    FieldName = fieldName,
                    Reason = ex.Message
                });
            }
        }
        finally
        {
            sw.Stop();
            _logger?.RecordWmiQuery(wmiNamespace, wqlQuery, category, fieldName, succeeded, sw.ElapsedMilliseconds, rows.Count, errCode, errMsg);
        }

        if (succeeded)
        {
            _cache[cacheKey] = rows;
        }

        return rows;
    }

    public void ClearCache() => _cache.Clear();
}

public static class ElevationHelper
{
    public static bool IsAdministrator()
    {
        try
        {
            using WindowsIdentity identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static string ResolveDefaultReportsDirectory()
    {
        try
        {
            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (!string.IsNullOrWhiteSpace(documents) && Directory.Exists(documents))
            {
                string reportsDir = Path.Combine(documents, "IT Device Reporting", "Reports");
                Directory.CreateDirectory(reportsDir);
                return reportsDir;
            }
        }
        catch
        {
            // Fallback to Desktop below
        }

        string desktop = ResolveDefaultDesktopDirectory();
        try
        {
            string fallback = Path.Combine(desktop, "IT Device Reporting", "Reports");
            Directory.CreateDirectory(fallback);
            return fallback;
        }
        catch
        {
            return desktop;
        }
    }

    public static string ResolveDefaultDesktopDirectory()
    {
        try
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (!string.IsNullOrWhiteSpace(desktop) && Directory.Exists(desktop))
            {
                return desktop;
            }
        }
        catch
        {
            // Fallback below
        }

        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(userProfile))
        {
            string candidate = Path.Combine(userProfile, "Desktop");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            return userProfile;
        }

        return AppContext.BaseDirectory;
    }

    public static string GetCurrentUserDisplay()
    {
        try
        {
            string domain = Environment.UserDomainName;
            string user = Environment.UserName;
            return string.IsNullOrWhiteSpace(domain) ? user : $"{domain}\\{user}";
        }
        catch
        {
            return Environment.UserName;
        }
    }

    /// <summary>
    /// Relaunches the current executable with UAC elevation using whitelist-validated arguments.
    /// The result tells a "No" of the user apart from a start that failed.
    /// </summary>
    public static ElevationResult TryRestartElevated(
        string languageCode,
        ReportMode mode,
        string outputDirectory,
        bool autoRun,
        bool includeInstalledSoftware = false,
        bool? includeDocx = null,
        bool maskSensitiveData = false,
        bool? enableNetworkProbe = null)
    {
        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            return ElevationResult.Failed;
        }

        IReadOnlyList<string> args = CommandLineGuard.BuildSafeArgumentList(
            languageCode,
            mode.ToString(),
            outputDirectory,
            autoRun,
            includeInstalledSoftware,
            includeDocx,
            maskSensitiveData,
            enableNetworkProbe);

        var psi = new ProcessStartInfo
        {
            FileName = exePath,
            UseShellExecute = true,
            Verb = "runas",
            WorkingDirectory = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory
        };

        // UseShellExecute=true requires Arguments string; quote with Win32 CommandLineToArgvW rules (safe for trailing '\').
        psi.Arguments = string.Join(" ", args.Select(SafeProcessRunner.EscapeWindowsArgument));

        try
        {
            using Process? started = Process.Start(psi);
            return started is not null ? ElevationResult.Started : ElevationResult.Failed;
        }
        catch (Exception ex)
        {
            return ElevationResults.FromError(ex);
        }
    }
}
