using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.Core.Services;

/// <summary>
/// Manages the centralized, persistent Report Archive (PDF/, HTML/, Archive/, Reports_Index.json)
/// with NTFS symlink/junction containment checks, cross-process Mutex concurrency locking,
/// and atomic index persistence.
/// </summary>
public sealed class ReportArchiveService
{
    private const string IndexFileName = "Reports_Index.json";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly JsonSerializerOptions ReadOptions = new() { RespectNullableAnnotations = true };

    public static string GetPdfDirectory(string archiveRoot) => Path.Combine(archiveRoot, "PDF");
    public static string GetHtmlDirectory(string archiveRoot) => Path.Combine(archiveRoot, "HTML");
    public static string GetArchiveDirectory(string archiveRoot) => Path.Combine(archiveRoot, "Archive");
    public static string GetIndexPath(string archiveRoot) => Path.Combine(archiveRoot, IndexFileName);

    public static void EnsureStructure(string archiveRoot)
    {
        string validated = PathSecurity.ValidateOutputDirectory(archiveRoot);
        Directory.CreateDirectory(GetPdfDirectory(validated));
        Directory.CreateDirectory(GetHtmlDirectory(validated));
        Directory.CreateDirectory(GetArchiveDirectory(validated));
    }

    /// <summary>
    /// Reads the index for display; never throws. A damaged index is replaced in memory by one built from the report
    /// files, so the user still sees every report. The file itself is only repaired by the next change.
    /// </summary>
    public ReportArchiveIndex LoadIndex(string archiveRoot)
    {
        try
        {
            return string.IsNullOrWhiteSpace(archiveRoot) ? new ReportArchiveIndex() : ReadIndex(archiveRoot, out _);
        }
        catch
        {
            return new ReportArchiveIndex();
        }
    }

    /// <summary>
    /// Reads the index before changing it. An index that exists but cannot be opened stops the change (an empty list must
    /// never be written over it); a damaged one is kept as a copy before the rebuilt list replaces it.
    /// </summary>
    private static ReportArchiveIndex LoadIndexForChange(string archiveRoot)
    {
        ReportArchiveIndex index = ReadIndex(archiveRoot, out bool damaged);
        if (damaged)
        {
            string copy = PathSecurity.SafeCombine(archiveRoot, $"Reports_Index.damaged-{DateTime.Now:yyyyMMdd-HHmmss-fff}.json");
            File.Copy(GetIndexPath(archiveRoot), copy, overwrite: false);
        }

        return index;
    }

    private static ReportArchiveIndex ReadIndex(string archiveRoot, out bool damaged)
    {
        damaged = false;
        string indexPath = GetIndexPath(archiveRoot);
        if (!File.Exists(indexPath)) return new ReportArchiveIndex();

        string json = File.ReadAllText(indexPath, Encoding.UTF8);
        ReportArchiveIndex? index = null;
        try
        {
            index = JsonSerializer.Deserialize<ReportArchiveIndex>(json, ReadOptions);
        }
        catch (JsonException)
        {
            // Handled below together with a file that only contains "null".
        }

        if (index is null)
        {
            damaged = true;
            index = RebuildFromReportFiles(archiveRoot);
        }

        string normalizedRoot = Path.GetFullPath(archiveRoot);
        index.Reports = index.Reports
            .Where(r => r is not null && !string.IsNullOrWhiteSpace(r.Id))
            .Select(r => SanitizeLoadedEntry(normalizedRoot, r))
            .OrderByDescending(r => r.CreatedAt)
            .ToList();
        return index;
    }

    /// <summary>Every report has a JSON file with its id, date and mode; the other formats share its file name.</summary>
    private static ReportArchiveIndex RebuildFromReportFiles(string archiveRoot)
    {
        var index = new ReportArchiveIndex();
        string archive = GetArchiveDirectory(archiveRoot);
        if (!Directory.Exists(archive)) return index;

        foreach (string jsonPath in Directory.EnumerateFiles(archive, "*.json", SearchOption.TopDirectoryOnly))
        {
            if (ReportDiffService.TryLoadJsonReport(jsonPath) is not { } report || string.IsNullOrWhiteSpace(report.Files.ReportId)) continue;
            string name = Path.GetFileNameWithoutExtension(jsonPath);
            string Existing(string directory, string extension)
            {
                string path = Path.Combine(directory, name + extension);
                return File.Exists(path) ? path : string.Empty;
            }

            index.Reports.Add(new ReportArchiveEntry
            {
                Id = report.Files.ReportId,
                DisplayName = name,
                Mode = report.Mode,
                LanguageCode = report.LanguageCode,
                CreatedAt = report.GeneratedAt,
                ComputerName = report.ComputerName,
                HealthScore = report.Health?.OverallScore,
                HtmlPath = Existing(GetHtmlDirectory(archiveRoot), ".html"),
                PdfPath = Existing(GetPdfDirectory(archiveRoot), ".pdf"),
                DocxPath = Existing(archive, ".docx"),
                CsvPath = Existing(archive, ".csv"),
                JsonPath = jsonPath,
            });
        }

        return index;
    }

    public ReportArchiveEntry RegisterReport(string archiveRoot, FullDeviceReport report)
    {
        return WithArchiveLock(archiveRoot, () =>
        {
            EnsureStructure(archiveRoot);
            ReportArchiveIndex index = LoadIndexForChange(archiveRoot);

            string id = string.IsNullOrWhiteSpace(report.Files.ReportId)
                ? Guid.NewGuid().ToString("N")[..12]
                : report.Files.ReportId;

            var entry = new ReportArchiveEntry
            {
                Id = id,
                DisplayName = string.IsNullOrWhiteSpace(report.Files.BaseFileName)
                    ? $"{report.ComputerName}_{report.Mode}_{report.GeneratedAt:yyyy-MM-dd_HH-mm}"
                    : report.Files.BaseFileName,
                Mode = report.Mode,
                LanguageCode = report.LanguageCode,
                CreatedAt = report.GeneratedAt,
                ComputerName = report.ComputerName,
                HealthScore = report.Health?.OverallScore,
                HtmlPath = report.Files.HtmlPath,
                PdfPath = report.Files.PdfPath,
                DocxPath = report.Files.DocxPath,
                CsvPath = report.Files.CsvPath,
                JsonPath = report.Files.JsonPath,
                OutputDirectory = archiveRoot
            };

            index.Reports.RemoveAll(r => r.Id.Equals(entry.Id, StringComparison.OrdinalIgnoreCase));
            index.Reports.Insert(0, entry);
            index.UpdatedAt = DateTimeOffset.Now;
            SaveIndex(archiveRoot, index);
            return entry;
        });
    }

    public ReportArchiveEntry? RenameReport(string archiveRoot, string reportId, string newName)
    {
        if (string.IsNullOrWhiteSpace(newName)) return null;
        string safeNewBase = PathSecurity.SanitizeFileSegment(newName, string.Empty);
        if (string.IsNullOrWhiteSpace(safeNewBase)) return null;

        return WithArchiveLock(archiveRoot, () =>
        {
            ReportArchiveIndex index = LoadIndexForChange(archiveRoot);
            ReportArchiveEntry? entry = index.Reports.FirstOrDefault(r => r.Id.Equals(reportId, StringComparison.OrdinalIgnoreCase));
            if (entry is null) return null;

            string fileBase = FindFreeBaseName(archiveRoot, entry, safeNewBase);
            var moved = new List<(string OldPath, string NewPath)>();
            try
            {
                entry.HtmlPath = TrySafeRenameFile(archiveRoot, entry.HtmlPath, fileBase, ".html", moved);
                entry.PdfPath = TrySafeRenameFile(archiveRoot, entry.PdfPath, fileBase, ".pdf", moved);
                entry.DocxPath = TrySafeRenameFile(archiveRoot, entry.DocxPath, fileBase, ".docx", moved);
                entry.CsvPath = TrySafeRenameFile(archiveRoot, entry.CsvPath, fileBase, ".csv", moved);
                entry.JsonPath = TrySafeRenameFile(archiveRoot, entry.JsonPath, fileBase, ".json", moved);
                entry.DisplayName = safeNewBase;

                index.UpdatedAt = DateTimeOffset.Now;
                SaveIndex(archiveRoot, index);
                return entry;
            }
            catch
            {
                // Roll back any partially renamed files so disk and Reports_Index.json remain consistent
                for (int i = moved.Count - 1; i >= 0; i--)
                {
                    try
                    {
                        if (File.Exists(moved[i].NewPath) && !File.Exists(moved[i].OldPath))
                        {
                            File.Move(moved[i].NewPath, moved[i].OldPath);
                        }
                    }
                    catch
                    {
                        // Best-effort rollback
                    }
                }

                throw;
            }
        });
    }

    /// <summary>
    /// Deletes a report and its files. Returns false when the report is unknown or one of its files is in use; it then stays
    /// in the list, so a file with personal data is never left behind unnoticed.
    /// </summary>
    public bool DeleteReport(string archiveRoot, string reportId)
    {
        return WithArchiveLock(archiveRoot, () =>
        {
            ReportArchiveIndex index = LoadIndexForChange(archiveRoot);
            ReportArchiveEntry? entry = index.Reports.FirstOrDefault(r => r.Id.Equals(reportId, StringComparison.OrdinalIgnoreCase));
            if (entry is null) return false;

            if (!TryDeleteFiles(archiveRoot, entry)) return false;

            index.Reports.Remove(entry);
            index.UpdatedAt = DateTimeOffset.Now;
            SaveIndex(archiveRoot, index);
            return true;
        });
    }

    public (int DeletedCount, int NotFoundCount, int InUseCount) DeleteReports(string archiveRoot, IEnumerable<string> reportIds)
    {
        ArgumentNullException.ThrowIfNull(reportIds);
        var idSet = new HashSet<string>(reportIds.Where(id => !string.IsNullOrWhiteSpace(id)), StringComparer.OrdinalIgnoreCase);
        if (idSet.Count == 0) return (0, 0, 0);

        return WithArchiveLock(archiveRoot, () =>
        {
            ReportArchiveIndex index = LoadIndexForChange(archiveRoot);
            int deleted = 0;
            int inUse = 0;

            var remaining = new List<ReportArchiveEntry>(index.Reports.Count);
            foreach (ReportArchiveEntry entry in index.Reports)
            {
                if (!idSet.Contains(entry.Id))
                {
                    remaining.Add(entry);
                }
                else if (TryDeleteFiles(archiveRoot, entry))
                {
                    deleted++;
                }
                else
                {
                    inUse++;
                    remaining.Add(entry);
                }
            }

            if (deleted > 0)
            {
                index.Reports = remaining;
                index.UpdatedAt = DateTimeOffset.Now;
                SaveIndex(archiveRoot, index);
            }

            return (deleted, Math.Max(0, idSet.Count - deleted - inUse), inUse);
        });
    }

    public int ExportReport(ReportArchiveEntry entry, string destinationDirectory)
    {
        string dest = PathSecurity.ValidateOutputDirectory(destinationDirectory);
        string archiveRoot = entry.OutputDirectory;
        int copied = 0;

        (string Path, string Ext)[] sources =
        [
            (entry.PdfPath, ".pdf"),
            (entry.HtmlPath, ".html"),
            (entry.JsonPath, ".json"),
            (entry.DocxPath, ".docx"),
            (entry.CsvPath, ".csv")
        ];

        foreach ((string path, string ext) in sources)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) continue;
            if (!string.IsNullOrWhiteSpace(archiveRoot))
            {
                if (!PathSecurity.IsAllowedReportFilePath(archiveRoot, path, ext)) continue;
            }
            else
            {
                if (!Path.GetExtension(path).Equals(ext, StringComparison.OrdinalIgnoreCase)) continue;
                if (PathSecurity.HasReparsePointInChain(path)) continue;
            }

            string destFile = PathSecurity.SafeCombine(dest, Path.GetFileName(path));
            if (Path.GetFullPath(path).Equals(Path.GetFullPath(destFile), StringComparison.OrdinalIgnoreCase))
            {
                // Exporting into the same directory where the file already lives — skip self-copy
                copied++;
                continue;
            }

            File.Copy(path, destFile, overwrite: true);
            copied++;
        }

        return copied;
    }

    private static ReportArchiveEntry SanitizeLoadedEntry(string archiveRoot, ReportArchiveEntry entry)
    {
        entry.OutputDirectory = archiveRoot;
        entry.HtmlPath = SanitizeIndexedFilePath(archiveRoot, entry.HtmlPath, ".html");
        entry.PdfPath = SanitizeIndexedFilePath(archiveRoot, entry.PdfPath, ".pdf");
        entry.DocxPath = SanitizeIndexedFilePath(archiveRoot, entry.DocxPath, ".docx");
        entry.CsvPath = SanitizeIndexedFilePath(archiveRoot, entry.CsvPath, ".csv");
        entry.JsonPath = SanitizeIndexedFilePath(archiveRoot, entry.JsonPath, ".json");
        return entry;
    }

    private static string SanitizeIndexedFilePath(string archiveRoot, string? path, string expectedExt)
    {
        if (string.IsNullOrWhiteSpace(path)) return string.Empty;
        if (!Path.GetExtension(path).Equals(expectedExt, StringComparison.OrdinalIgnoreCase)) return string.Empty;
        return PathSecurity.IsPathSafelyInsideRoot(archiveRoot, path) ? path : string.Empty;
    }

    private static T WithArchiveLock<T>(string archiveRoot, Func<T> action)
    {
        string normalized = Path.GetFullPath(archiveRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToUpperInvariant();
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..16];
        string mutexName = $"Local\\ITDeviceReporting_Archive_{hash}";

        using var mutex = new Mutex(initiallyOwned: false, name: mutexName);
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
                throw new TimeoutException("Timed out waiting for exclusive access to the report archive lock.");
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

    private static void SaveIndex(string archiveRoot, ReportArchiveIndex index)
    {
        string path = GetIndexPath(archiveRoot);
        string json = JsonSerializer.Serialize(index, JsonOptions);
        PathSecurity.AtomicWriteAllText(path, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    /// <summary>
    /// The files of a report belong together by name (a lost list is rebuilt that way), so a number is added to all of
    /// them when any format of that name is already used by another report.
    /// </summary>
    private static string FindFreeBaseName(string archiveRoot, ReportArchiveEntry entry, string wanted)
    {
        string archive = GetArchiveDirectory(archiveRoot);
        var own = new HashSet<string>(
            new[] { entry.HtmlPath, entry.PdfPath, entry.DocxPath, entry.CsvPath, entry.JsonPath }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(Path.GetFullPath),
            StringComparer.OrdinalIgnoreCase);
        bool IsTaken(string name) => new[]
        {
            Path.Combine(GetHtmlDirectory(archiveRoot), name + ".html"),
            Path.Combine(GetPdfDirectory(archiveRoot), name + ".pdf"),
            Path.Combine(archive, name + ".docx"),
            Path.Combine(archive, name + ".csv"),
            Path.Combine(archive, name + ".json"),
        }.Any(path => File.Exists(path) && !own.Contains(Path.GetFullPath(path)));

        string candidate = wanted;
        for (int i = 1; IsTaken(candidate); i++) candidate = $"{wanted}_{i}";
        return candidate;
    }

    private static string TrySafeRenameFile(
        string archiveRoot,
        string currentPath,
        string safeBaseName,
        string expectedExt,
        List<(string OldPath, string NewPath)> movedTracker)
    {
        if (string.IsNullOrWhiteSpace(currentPath) || !File.Exists(currentPath)) return currentPath;
        if (!PathSecurity.IsAllowedReportFilePath(archiveRoot, currentPath, expectedExt)) return currentPath;

        string candidate = PathSecurity.SafeCombine(Path.GetDirectoryName(currentPath)!, safeBaseName + expectedExt);
        if (!candidate.Equals(currentPath, StringComparison.OrdinalIgnoreCase))
        {
            File.Move(currentPath, candidate);
            movedTracker.Add((currentPath, candidate));
        }

        return candidate;
    }

    /// <summary>Deletes all files of a report. The JSON goes last: the list can be rebuilt from it.</summary>
    private static bool TryDeleteFiles(string archiveRoot, ReportArchiveEntry entry)
    {
        bool all = true;
        foreach (string path in new[] { entry.HtmlPath, entry.PdfPath, entry.DocxPath, entry.CsvPath, entry.JsonPath })
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || !PathSecurity.IsPathSafelyInsideRoot(archiveRoot, path)) continue;
            if (path == entry.JsonPath && !all) break;
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                all = false;
            }
        }

        return all;
    }
}
