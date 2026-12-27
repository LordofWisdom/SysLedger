namespace ITDeviceReporting.Security;

/// <summary>
/// Copies the settings before a new version writes to them, so going back to the earlier version also brings its
/// settings back (docs/ROLLBACK.md). Only the two settings files: templates, logo and reports are not changed by an update.
/// </summary>
public static class SettingsBackup
{
    public const int VersionsKept = 3;
    private const string FolderPrefix = "before-";
    private static readonly string[] FileNames = ["preferences.json", "settings.json"];

    public static string Folder(string root) => Path.Combine(root, "Backups");

    /// <summary>Makes one copy per version. Returns false when there was nothing to copy or the copy exists already.</summary>
    public static bool Create(string root, string newVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentException.ThrowIfNullOrWhiteSpace(newVersion);

        List<string> files = FileNames.Select(name => Path.Combine(root, name)).Where(File.Exists).ToList();
        string target = Path.Combine(Folder(root), FolderPrefix + newVersion);
        if (files.Count == 0 || Directory.Exists(target)) return false;

        // Filled under another name first: a copy that was cut off must not look like a complete one.
        string unfinished = target + ".tmp";
        if (Directory.Exists(unfinished)) Directory.Delete(unfinished, recursive: true);
        Directory.CreateDirectory(unfinished);
        foreach (string file in files) File.Copy(file, Path.Combine(unfinished, Path.GetFileName(file)));
        Directory.Move(unfinished, target);

        foreach (string old in Directory.EnumerateDirectories(Folder(root), FolderPrefix + "*")
                     .OrderByDescending(Directory.GetCreationTimeUtc).Skip(VersionsKept).ToList())
        {
            Directory.Delete(old, recursive: true);
        }

        return true;
    }

    /// <summary>Used when the remembered details are cleared: a copy would keep them.</summary>
    public static void DeleteAll(string root)
    {
        string folder = Folder(root);
        if (!Directory.Exists(folder)) return;
        foreach (string copy in Directory.EnumerateDirectories(folder, FolderPrefix + "*").ToList()) Directory.Delete(copy, recursive: true);
    }
}
