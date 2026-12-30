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

    /// <param name="logAs">Written to the log instead of the query, for a query that contains the name of the computer.</param>
    public IReadOnlyList<WmiRow> Query(
        string wmiNamespace,
        string wqlQuery,
        string category,
        string fieldName,
        IList<CollectionWarning> warnings,
        bool recordWarningOnError = true,
        string? logAs = null)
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
            _logger?.RecordWmiQuery(wmiNamespace, logAs ?? wqlQuery, category, fieldName, succeeded, sw.ElapsedMilliseconds, rows.Count, errCode, errMsg);
        }

        if (succeeded)
        {
            _cache[cacheKey] = rows;
        }

        return rows;
    }

    /// <summary>True when Windows answered this query before, also with "nothing there". A failed query proves nothing.</summary>
    public bool WasAnswered(string wmiNamespace, string wqlQuery) => _cache.ContainsKey($"{wmiNamespace}|{wqlQuery}");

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

    /// <summary>
    /// The default report folder. It belongs to the person signed in to Windows, also when the program runs under an
    /// administrator account whose password was typed.
    /// </summary>
    public static string ResolveDefaultReportsDirectory()
    {
        SessionUser person = SessionUser.Current;
        if (person.IsOtherAccount && FirstUsable(ReportFolderRules.Candidates(person.Folders), person.Folders.Profile) is { } folder)
        {
            return folder;
        }

        AccountFolders own = SessionUser.OwnFolders();
        return FirstUsable(ReportFolderRules.Candidates(own), linksBelow: null) ?? ResolveDefaultDesktopDirectory();
    }

    /// <summary>The folder of the last run when the person at the computer can open it, otherwise the default folder.</summary>
    public static string ResolveReportsDirectory(string? savedFolder)
    {
        SessionUser person = SessionUser.Current;
        bool usable = !string.IsNullOrWhiteSpace(savedFolder)
            && (!person.IsOtherAccount || ReportFolderRules.IsSavedFolderFor(savedFolder, person.Folders, SessionUser.OwnFolders()));
        return usable ? ValidateReportsDirectory(savedFolder!) : ResolveDefaultReportsDirectory();
    }

    /// <summary>
    /// Checks that the folder accepts files. Below the profile of another person a link is refused, because it could send
    /// the files of an elevated program to any place.
    /// </summary>
    /// <exception cref="IOException">The folder cannot be reached.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder does not accept files.</exception>
    public static string ValidateReportsDirectory(string folder)
    {
        SessionUser person = SessionUser.Current;
        if (person.IsOtherAccount && ReportFolderRules.IsSameOrBelow(folder, person.Folders.Profile) && HasLink(folder, person.Folders.Profile))
        {
            throw new UnauthorizedAccessException("The report folder of the person contains a link.");
        }

        return NetworkFolder.Validate(folder);
    }

    private static bool HasLink(string folder, string stopAt) => NetworkFolder.Ask(folder, () => PathSecurity.HasReparsePointInChain(folder, stopAt));

    private static string[] SystemFolders() => new[]
    {
        Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData,
    }.Select(Environment.GetFolderPath).ToArray();

    /// <summary>True when the folder lies in the profile of the administrator account, where the person at the computer cannot open it.</summary>
    public static bool IsHiddenFromSessionUser(string folder) =>
        SessionUser.Current.IsOtherAccount && ReportFolderRules.IsSameOrBelow(folder, SessionUser.OwnFolders().Profile);

    /// <summary>The first folder that exists or can be created and accepts files.</summary>
    /// <param name="linksBelow">
    /// A profile whose owner is someone else: a link in it could send files of an elevated program to any place, so such
    /// a folder is skipped. Null for the folders of the own account.
    /// </param>
    private static string? FirstUsable(IEnumerable<string> folders, string? linksBelow)
    {
        foreach (string folder in folders)
        {
            try
            {
                if (linksBelow is not null && (ReportFolderRules.IsPlaceOfOthers(folder, linksBelow, SystemFolders()) || HasLink(folder, linksBelow))) continue;
                // Only the last two folders are ours; a Documents folder that is gone is not created again
                string? parent = Path.GetDirectoryName(Path.GetDirectoryName(folder));
                if (parent is null || !NetworkFolder.Exists(parent)) continue;
                return NetworkFolder.Validate(folder);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
            {
                // The next folder may work
            }
        }

        return null;
    }

    /// <summary>The desktop where dialogs start: the one of the person signed in to Windows.</summary>
    public static string ResolveDefaultDesktopDirectory()
    {
        AccountFolders own = SessionUser.OwnFolders();
        AccountFolders person = SessionUser.Current.Folders;
        return new[] { person.Desktop, person.Profile, own.Desktop, Path.Combine(own.Profile, "Desktop"), own.Profile }
            .FirstOrDefault(folder => !string.IsNullOrWhiteSpace(folder) && NetworkFolder.Exists(folder)) ?? AppContext.BaseDirectory;
    }

    /// <summary>DOMAIN\name of the person signed in to Windows, not of an administrator whose password was typed.</summary>
    public static string GetCurrentUserDisplay() => SessionUser.Current.DisplayName;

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
            NetworkFolder.WithoutDriveLetter(outputDirectory),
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
