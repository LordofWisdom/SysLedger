using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.Reporting;

/// <summary>Makes a PDF without identifying data from a saved report, for people outside the organization.</summary>
public static class MaskedReportCopy
{
    /// <summary>Folder in the report archive. The list of reports does not look there, so a copy is not a second report.</summary>
    public static string DirectoryIn(string archiveRoot) => Path.Combine(archiveRoot, "Shared");

    /// <summary>
    /// Reads the report from its JSON file, masks it like a report that was created masked and writes the PDF in the
    /// language of the report. The original files stay as they are.
    /// </summary>
    /// <returns>The path of the PDF.</returns>
    public static string Create(string archiveRoot, string jsonPath, byte[]? aliasKey = null, SafeDiagnosticLogger? logger = null)
    {
        FullDeviceReport report = ReadMasked(archiveRoot, jsonPath, aliasKey, logger);
        var loc = new JsonLocalizer(report.LanguageCode);
        string directory = PathSecurity.ValidateOutputDirectory(DirectoryIn(archiveRoot));
        string prefix = loc.Get(report.Mode switch
        {
            ReportMode.Advanced => "report.filePrefix.advanced",
            ReportMode.OnePageSummary => "report.filePrefix.onePage",
            _ => "report.filePrefix.standard"
        });
        string path = PathSecurity.SafeCombine(directory, PathSecurity.BuildUniqueBaseName(directory, report.ComputerName, prefix, report.GeneratedAt) + ".pdf");
        return new PdfReportGenerator(new HtmlReportGenerator()).Generate(report, loc, path);
    }

    /// <summary>The saved report with every identifying value replaced.</summary>
    internal static FullDeviceReport ReadMasked(string archiveRoot, string jsonPath, byte[]? aliasKey, SafeDiagnosticLogger? logger = null)
    {
        if (!PathSecurity.IsAllowedReportFilePath(archiveRoot, jsonPath, ".json")) throw new FileNotFoundException("The saved report cannot be read.");
        FullDeviceReport report = ReportDiffService.TryLoadJsonReport(jsonPath, logger) ?? throw new InvalidDataException("The saved report cannot be read.");
        if (!report.IsMasked)
        {
            byte[] key = aliasKey ?? MaskAliasKeyStore.GetOrCreate();
            Func<string?, string> late = SensitiveDataMasker.CreateFreeTextRedactor(report, key);
            string skipped = late(report.Files.PdfSkippedReason);
            SensitiveDataMasker.Apply(report, key);
            report.Files.PdfSkippedReason = skipped;
        }

        return report;
    }
}
