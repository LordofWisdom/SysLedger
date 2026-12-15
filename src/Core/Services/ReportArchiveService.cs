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

    public ReportArchiveIndex LoadIndex(string archiveRoot)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(archiveRoot)) return new ReportArchiveIndex();
            string indexPath = GetIndexPath(archiveRoot);
            if (!File.Exists(indexPath)) return new ReportArchiveIndex();

            string json = File.ReadAllText(indexPath, Encoding.UTF8);
            ReportArchiveIndex? idx = JsonSerializer.Deserialize<ReportArchiveIndex>(json);
            if (idx is null) return new ReportArchiveIndex();

            idx.Reports = idx.Reports
                .Where(r => r is not null && !string.IsNullOrWhiteSpace(r.Id))
                .OrderByDescending(r => r.CreatedAt)
                .ToList();
            return idx;
        }
        catch
        {
            return new ReportArchiveIndex();
        }
    }

    public ReportArchiveEntry RegisterReport(string archiveRoot, FullDeviceReport report)
    {
        return WithArchiveLock(archiveRoot, () =>
        {
            EnsureStructure(archiveRoot);
            ReportArchiveIndex index = LoadIndex(archiveRoot);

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
            ReportArchiveIndex index = LoadIndex(archiveRoot);
            ReportArchiveEntry? entry = index.Reports.FirstOrDefault(r => r.Id.Equals(reportId, StringComparison.OrdinalIgnoreCase));
            if (entry is null) return null;

            entry.HtmlPath = TrySafeRenameFile(archiveRoot, entry.HtmlPath, safeNewBase, ".html");
            entry.PdfPath = TrySafeRenameFile(archiveRoot, entry.PdfPath, safeNewBase, ".pdf");
            entry.DocxPath = TrySafeRenameFile(archiveRoot, entry.DocxPath, safeNewBase, ".docx");
            entry.CsvPath = TrySafeRenameFile(archiveRoot, entry.CsvPath, safeNewBase, ".csv");
            entry.JsonPath = TrySafeRenameFile(archiveRoot, entry.JsonPath, safeNewBase, ".json");
            entry.DisplayName = safeNewBase;

            index.UpdatedAt = DateTimeOffset.Now;
            SaveIndex(archiveRoot, index);
            return entry;
        });
    }

    public bool DeleteReport(string archiveRoot, string reportId)
    {
        return WithArchiveLock(archiveRoot, () =>
        {
            ReportArchiveIndex index = LoadIndex(archiveRoot);
            ReportArchiveEntry? entry = index.Reports.FirstOrDefault(r => r.Id.Equals(reportId, StringComparison.OrdinalIgnoreCase));
            if (entry is null) return false;

            TrySafeDeleteFile(archiveRoot, entry.HtmlPath);
            TrySafeDeleteFile(archiveRoot, entry.PdfPath);
            TrySafeDeleteFile(archiveRoot, entry.DocxPath);
            TrySafeDeleteFile(archiveRoot, entry.CsvPath);
            TrySafeDeleteFile(archiveRoot, entry.JsonPath);

            index.Reports.Remove(entry);
            index.UpdatedAt = DateTimeOffset.Now;
            SaveIndex(archiveRoot, index);
            return true;
        });
    }

    public (int DeletedCount, int NotFoundCount) DeleteReports(string archiveRoot, IEnumerable<string> reportIds)
    {
        ArgumentNullException.ThrowIfNull(reportIds);
        var idSet = new HashSet<string>(reportIds.Where(id => !string.IsNullOrWhiteSpace(id)), StringComparer.OrdinalIgnoreCase);
        if (idSet.Count == 0) return (0, 0);

        return WithArchiveLock(archiveRoot, () =>
        {
            ReportArchiveIndex index = LoadIndex(archiveRoot);
            int deleted = 0;

            var remaining = new List<ReportArchiveEntry>(index.Reports.Count);
            foreach (ReportArchiveEntry entry in index.Reports)
            {
                if (idSet.Contains(entry.Id))
                {
                    TrySafeDeleteFile(archiveRoot, entry.HtmlPath);
                    TrySafeDeleteFile(archiveRoot, entry.PdfPath);
                    TrySafeDeleteFile(archiveRoot, entry.DocxPath);
                    TrySafeDeleteFile(archiveRoot, entry.CsvPath);
                    TrySafeDeleteFile(archiveRoot, entry.JsonPath);
                    deleted++;
                }
                else
                {
                    remaining.Add(entry);
                }
            }

            if (deleted > 0)
            {
                index.Reports = remaining;
                index.UpdatedAt = DateTimeOffset.Now;
                SaveIndex(archiveRoot, index);
            }

            return (deleted, Math.Max(0, idSet.Count - deleted));
        });
    }

    public int ExportReport(ReportArchiveEntry entry, string destinationDirectory)
    {
        string dest = PathSecurity.ValidateOutputDirectory(destinationDirectory);
        int copied = 0;

        foreach (string path in new[] { entry.PdfPath, entry.HtmlPath, entry.JsonPath, entry.DocxPath, entry.CsvPath })
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) continue;
            if (PathSecurity.HasReparsePointInChain(path)) continue;
            string destFile = PathSecurity.SafeCombine(dest, Path.GetFileName(path));
            File.Copy(path, destFile, overwrite: true);
            copied++;
        }

        return copied;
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

    private static string TrySafeRenameFile(string archiveRoot, string currentPath, string safeBaseName, string expectedExt)
    {
        if (string.IsNullOrWhiteSpace(currentPath) || !File.Exists(currentPath)) return currentPath;
        if (!PathSecurity.IsPathSafelyInsideRoot(archiveRoot, currentPath)) return currentPath;

        string dir = Path.GetDirectoryName(currentPath)!;
        string candidate = PathSecurity.SafeCombine(dir, safeBaseName + expectedExt);
        int suffix = 1;
        while (File.Exists(candidate) && !candidate.Equals(currentPath, StringComparison.OrdinalIgnoreCase))
        {
            candidate = PathSecurity.SafeCombine(dir, $"{safeBaseName}_{suffix}{expectedExt}");
            suffix++;
        }

        if (!candidate.Equals(currentPath, StringComparison.OrdinalIgnoreCase))
        {
            File.Move(currentPath, candidate);
        }

        return candidate;
    }

    private static void TrySafeDeleteFile(string archiveRoot, string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return;
        if (!PathSecurity.IsPathSafelyInsideRoot(archiveRoot, filePath)) return;

        try
        {
            File.Delete(filePath);
        }
        catch
        {
            // Ignore locked file errors while cleaning index
        }
    }
}
