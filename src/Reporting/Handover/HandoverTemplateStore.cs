using ITDeviceReporting.Security;

namespace ITDeviceReporting.Reporting.Handover;

/// <summary>
/// Keeps validated copies of organization templates under %LocalAppData%\ITDeviceReporting\Templates.
/// Only templates that pass validation are stored, so later form generation never meets an unknown tag.
/// </summary>
public static class HandoverTemplateStore
{
    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ITDeviceReporting", "Templates");

    /// <summary>Validates and copies a template; returns the stored path. Throws <see cref="HandoverTemplateException"/> when invalid.</summary>
    public static string Import(string sourcePath, string? targetDirectory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        DocxTemplateValidationResult validation = DocxTemplateEngine.Validate(sourcePath);
        if (!validation.IsValid) throw new HandoverTemplateException(validation);

        return ImportBytes(File.ReadAllBytes(sourcePath), Path.GetFileName(sourcePath), targetDirectory);
    }

    /// <summary>Validates and stores a template held in memory (for example one whose fields were tagged automatically).</summary>
    public static string ImportBytes(byte[] template, string fileName, string? targetDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        DocxTemplateValidationResult validation = DocxTemplateEngine.Validate(template, fileName);
        if (!validation.IsValid) throw new HandoverTemplateException(validation);

        string dir = targetDirectory ?? DefaultDirectory;
        Directory.CreateDirectory(dir);

        string stem = PathSecurity.SanitizeFileSegment(Path.GetFileNameWithoutExtension(fileName), "template");
        string target = PathSecurity.SafeCombine(dir, stem + ".docx");
        for (int i = 2; File.Exists(target); i++)
        {
            target = PathSecurity.SafeCombine(dir, $"{stem}_{i}.docx");
        }

        using var fs = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        fs.Write(template);
        return target;
    }

    public static IReadOnlyList<string> List(string? directory = null)
    {
        string dir = directory ?? DefaultDirectory;
        if (!Directory.Exists(dir)) return [];
        return Directory.EnumerateFiles(dir, "*.docx", SearchOption.TopDirectoryOnly)
            .Where(f => !Path.GetFileName(f).StartsWith("~$", StringComparison.Ordinal))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
