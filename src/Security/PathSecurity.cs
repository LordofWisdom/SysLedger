using System.Globalization;
using System.Text;

namespace ITDeviceReporting.Security;

public static class PathSecurity
{
    private static readonly char[] ExtraUnsafeChars = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    private static readonly HashSet<string> WindowsReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        "COM\u00B9", "COM\u00B2", "COM\u00B3", "LPT\u00B9", "LPT\u00B2", "LPT\u00B3"
    };

    private const int MaxSegmentLength = 80;

    /// <summary>
    /// A complete file name may be longer than one segment: it holds a segment, a possible "_2" that makes it unique
    /// and the extension. Cutting those off loses the file type or makes the search for a free name endless.
    /// </summary>
    private const int MaxFileNameLength = 200;

    /// <summary>
    /// Sanitizes a single filename segment so it cannot contain directory separators or traversal sequences.
    /// </summary>
    public static string SanitizeFileSegment(string? segment, string fallback = "DEVICE") =>
        Shorten(Clean(segment, fallback), MaxSegmentLength);

    private static string Shorten(string name, int maxLength)
    {
        if (name.Length <= maxLength) return name;
        int end = char.IsHighSurrogate(name[maxLength - 1]) ? maxLength - 1 : maxLength;
        return name[..end].TrimEnd('.', ' ');
    }

    private static string Clean(string? segment, string fallback)
    {
        if (string.IsNullOrWhiteSpace(segment))
        {
            return fallback;
        }

        char[] invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(segment.Length);
        foreach (char c in segment.Trim())
        {
            if (Array.IndexOf(invalid, c) >= 0 || Array.IndexOf(ExtraUnsafeChars, c) >= 0 || char.IsControl(c))
            {
                sb.Append('_');
            }
            else
            {
                sb.Append(c);
            }
        }

        string cleaned = sb.ToString().Trim('.', ' ');
        while (cleaned.Contains("..", StringComparison.Ordinal))
        {
            cleaned = cleaned.Replace("..", "_", StringComparison.Ordinal);
        }

        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return fallback;
        }

        // Windows looks only at the part before the first dot: "CON.tar.gz" is still the console device.
        string stem = cleaned.Split('.', 2)[0].TrimEnd(' ');
        if (WindowsReservedNames.Contains(stem))
        {
            cleaned = "_" + cleaned;
        }

        return cleaned;
    }

    /// <summary>
    /// Validates an output directory path, preventing null bytes, relative traversal tricks, and non-writable locations.
    /// </summary>
    public static string ValidateOutputDirectory(string? directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath))
        {
            throw new ArgumentException("Output directory cannot be empty.", nameof(directoryPath));
        }

        if (directoryPath.Contains('\0'))
        {
            throw new ArgumentException("Output directory contains invalid characters.", nameof(directoryPath));
        }

        string fullPath = Path.GetFullPath(directoryPath.Trim());
        if (!Directory.Exists(fullPath))
        {
            Directory.CreateDirectory(fullPath);
        }

        VerifyDirectoryWritable(fullPath);
        return fullPath;
    }

    public static bool IsSameFile(string first, string second) =>
        Path.GetFullPath(first).Equals(Path.GetFullPath(second), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Verifies that the target directory permits creating and deleting a small probe file so report generation fails fast on read-only folders.
    /// </summary>
    public static void VerifyDirectoryWritable(string directoryPath)
    {
        string probe = Path.Combine(directoryPath, $".itr_writecheck_{Guid.NewGuid():N}.tmp");
        try
        {
            using (FileStream fs = File.Create(probe, 64, FileOptions.DeleteOnClose))
            {
                fs.WriteByte(0);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            throw new UnauthorizedAccessException($"Output directory is not writable: {directoryPath}", ex);
        }
    }

    /// <summary>
    /// Atomically writes text content using a temporary file in the destination directory and atomic move/replace.
    /// Prevents truncated or corrupted report files if the process is interrupted mid-write.
    /// </summary>
    public static void AtomicWriteAllText(string targetFilePath, string content, Encoding encoding)
    {
        string dir = Path.GetDirectoryName(targetFilePath) ?? throw new ArgumentException("Invalid target path.", nameof(targetFilePath));
        string tempPath = Path.Combine(dir, $".{Path.GetFileName(targetFilePath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using (var writer = new StreamWriter(stream, encoding, bufferSize: 4096, leaveOpen: true))
                {
                    writer.Write(content);
                }

                // Without this a power cut right after the rename can leave an empty file under the final name.
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, targetFilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { /* Best-effort cleanup */ }
            }
        }
    }

    /// <summary>
    /// Creates a file that must not exist yet. When writing fails half way (disk full, drive removed) the cut-off file is
    /// deleted, so it cannot be mistaken for a complete one.
    /// </summary>
    public static void WriteNewFile(string path, Action<Stream> write)
    {
        ArgumentNullException.ThrowIfNull(write);
        var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream)
            {
                write(stream);
                stream.Flush();
            }
        }
        catch
        {
            try { File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* best effort */ }
            throw;
        }
    }

    /// <summary>
    /// Combines an output directory and a sanitized filename, verifying the resolved path stays inside the base directory.
    /// </summary>
    public static string SafeCombine(string baseDirectory, string fileName)
    {
        string normalizedBase = Path.GetFullPath(baseDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        string cleanName = Clean(Path.GetFileName(fileName), "report");
        string extension = Path.GetExtension(cleanName);
        if (extension.Length > 20) extension = string.Empty;
        string safeName = Shorten(cleanName[..^extension.Length], MaxFileNameLength - extension.Length) + extension;
        string combined = Path.GetFullPath(Path.Combine(normalizedBase, safeName));

        if (!combined.StartsWith(normalizedBase, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("Resolved file path escapes the target output directory.");
        }

        return combined;
    }

    /// <summary>
    /// Generates a unique base report filename inside the target directory (and optional companion directories)
    /// without colliding with existing files.
    /// </summary>
    public static string BuildUniqueBaseName(string outputDirectory, string computerName, string prefix, DateTimeOffset timestamp) =>
        BuildUniqueBaseName(outputDirectory, computerName, prefix, timestamp, null, null);

    public static string BuildUniqueBaseName(
        string outputDirectory,
        string computerName,
        string prefix,
        DateTimeOffset timestamp,
        string? pdfDirectory,
        string? archiveDirectory)
    {
        string safeHost = SanitizeFileSegment(computerName, "PC");
        string safePrefix = SanitizeFileSegment(prefix, "Report");
        string stamp = timestamp.ToString("yyyy-MM-dd_HH-mm", CultureInfo.InvariantCulture);
        string baseName = $"{safeHost}_{safePrefix}_{stamp}";

        string pdfDir = string.IsNullOrWhiteSpace(pdfDirectory) ? outputDirectory : pdfDirectory;
        string archDir = string.IsNullOrWhiteSpace(archiveDirectory) ? outputDirectory : archiveDirectory;

        string candidate = baseName;
        int suffix = 1;
        while (File.Exists(SafeCombine(outputDirectory, candidate + ".html")) ||
               File.Exists(SafeCombine(pdfDir, candidate + ".pdf")) ||
               File.Exists(SafeCombine(archDir, candidate + ".docx")) ||
               File.Exists(SafeCombine(archDir, candidate + ".csv")) ||
               File.Exists(SafeCombine(archDir, candidate + ".json")))
        {
            candidate = $"{baseName}_{suffix}";
            suffix++;
        }

        return candidate;
    }

    /// <summary>
    /// Returns true ONLY for genuine filesystem symlinks or NTFS directory junctions
    /// (IO_REPARSE_TAG_SYMLINK / IO_REPARSE_TAG_MOUNT_POINT), while allowing benign Windows
    /// cloud-filter reparse points such as OneDrive Known Folder Move / Files On-Demand.
    /// </summary>
    public static bool IsSymlinkOrJunction(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return true;

        try
        {
            bool isFile = File.Exists(path);
            bool isDir = !isFile && Directory.Exists(path);
            if (!isFile && !isDir) return false;

            FileAttributes attrs = File.GetAttributes(path);
            if ((attrs & FileAttributes.ReparsePoint) == 0)
            {
                return false;
            }

            FileSystemInfo info = isFile ? new FileInfo(path) : new DirectoryInfo(path);
            return info.LinkTarget is not null;
        }
        catch
        {
            return true;
        }
    }

    /// <summary>
    /// Checks whether the target file/directory or any ancestor up to an optional stop root is an NTFS symlink/junction.
    /// Prevents elevated file operations from following malicious directory junctions outside the archive root,
    /// without breaking legitimate OneDrive Known Folder Move (cloud-filter) folders.
    /// </summary>
    public static bool HasReparsePointInChain(string path, string? stopAtRoot = null)
    {
        if (string.IsNullOrWhiteSpace(path)) return true;

        string fullPath = Path.GetFullPath(path);
        string? normalizedStop = string.IsNullOrWhiteSpace(stopAtRoot)
            ? null
            : Path.GetFullPath(stopAtRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        string? current = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (IsSymlinkOrJunction(current))
            {
                return true;
            }

            if (normalizedStop is not null && current.Equals(normalizedStop, StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            string? parent = Path.GetDirectoryName(current);
            if (string.IsNullOrWhiteSpace(parent) || parent.Equals(current, StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            current = parent;
        }

        return false;
    }

    /// <summary>
    /// Validates that a report file path exists, stays strictly inside the archive root (no symlink/junction escape),
    /// and has one of the explicitly allowed file extensions (e.g. ".pdf", ".html").
    /// </summary>
    public static bool IsAllowedReportFilePath(string rootDir, string? targetPath, params string[] allowedExtensions)
    {
        if (string.IsNullOrWhiteSpace(rootDir) || string.IsNullOrWhiteSpace(targetPath)) return false;
        if (!File.Exists(targetPath)) return false;

        if (allowedExtensions is { Length: > 0 })
        {
            string ext = Path.GetExtension(targetPath);
            bool extOk = false;
            foreach (string allowed in allowedExtensions)
            {
                if (ext.Equals(allowed, StringComparison.OrdinalIgnoreCase))
                {
                    extOk = true;
                    break;
                }
            }

            if (!extOk) return false;
        }

        return IsPathSafelyInsideRoot(rootDir, targetPath);
    }

    /// <summary>
    /// Verifies that targetPath strictly resides inside rootDir AND does not traverse any NTFS symlink or junction.
    /// </summary>
    public static bool IsPathSafelyInsideRoot(string rootDir, string targetPath)
    {
        if (string.IsNullOrWhiteSpace(rootDir) || string.IsNullOrWhiteSpace(targetPath)) return false;

        string normalizedRoot = Path.GetFullPath(rootDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        string normalizedTarget = Path.GetFullPath(targetPath);

        if (!normalizedTarget.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (HasReparsePointInChain(normalizedTarget, normalizedRoot))
        {
            return false;
        }

        try
        {
            FileSystemInfo? resolved = File.Exists(normalizedTarget)
                ? File.ResolveLinkTarget(normalizedTarget, returnFinalTarget: true)
                : Directory.Exists(normalizedTarget)
                    ? Directory.ResolveLinkTarget(normalizedTarget, returnFinalTarget: true)
                    : null;

            if (resolved is not null &&
                !Path.GetFullPath(resolved.FullName).StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        catch
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Validates that an external executable resides inside a protected Windows directory
    /// (System32, Program Files, or Program Files (x86)) and is not a symlink/junction.
    /// </summary>
    public static bool IsTrustedProtectedExecutable(string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath)) return false;

        string fullPath = Path.GetFullPath(executablePath);
        string[] protectedRoots =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
        ];

        bool insideProtected = false;
        foreach (string root in protectedRoots)
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            string normRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (fullPath.StartsWith(normRoot, StringComparison.OrdinalIgnoreCase))
            {
                insideProtected = true;
                break;
            }
        }

        if (!insideProtected) return false;
        return !HasReparsePointInChain(fullPath);
    }
}
