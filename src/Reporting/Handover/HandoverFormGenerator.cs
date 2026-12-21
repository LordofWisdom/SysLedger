using System.Security.Cryptography;
using ITDeviceReporting.Core.Handover;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.Reporting.Handover;

public sealed class HandoverFormResult
{
    public string DocxPath { get; init; } = string.Empty;
    public string RecordPath { get; init; } = string.Empty;
    public HandoverRecord Record { get; init; } = new();
}

/// <summary>Raised when a template fails validation; <see cref="Validation"/> carries the error codes.</summary>
public sealed class HandoverTemplateException : Exception
{
    public HandoverTemplateException()
    {
    }

    public HandoverTemplateException(string message) : base(message)
    {
    }

    public HandoverTemplateException(string message, Exception innerException) : base(message, innerException)
    {
    }

    public HandoverTemplateException(DocxTemplateValidationResult validation)
        : base("Handover template is not valid: " + string.Join(", ", validation?.Errors ?? []))
    {
        Validation = validation;
    }

    public DocxTemplateValidationResult? Validation { get; }
}

/// <summary>
/// Produces the signed-on-paper form (.docx) and its analytics record (.handover.json + rebuilt CSV files)
/// in one handover folder. Nothing leaves the machine.
/// </summary>
public static class HandoverFormGenerator
{
    public static HandoverFormResult Generate(
        FullDeviceReport report,
        HandoverFormRequest request,
        string templatePath,
        string handoverDirectory,
        ILocalizer loc)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(loc);
        ArgumentException.ThrowIfNullOrWhiteSpace(templatePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(handoverDirectory);

        // Refuse masked reports before touching any file.
        HandoverRecord record = HandoverRecordFactory.Create(report, request, loc);

        var info = new FileInfo(templatePath);
        if (!info.Exists) throw new FileNotFoundException("Handover template not found.", templatePath);
        if (info.Length > DocxTemplateEngine.MaxTemplateBytes) throw new HandoverTemplateException("Handover template is too large.");

        byte[] template = File.ReadAllBytes(templatePath);
        DocxTemplateValidationResult validation = DocxTemplateEngine.Validate(template, info.Name);
        if (!validation.IsValid) throw new HandoverTemplateException(validation);

        record.TemplateName = info.Name;
        record.TemplateSha256 = Convert.ToHexString(SHA256.HashData(template));

        byte[] filled = DocxTemplateEngine.Fill(
            template,
            HandoverRecordFactory.BuildTagValues(record, report, loc),
            HandoverRecordFactory.BuildItemRows(record, loc));

        Directory.CreateDirectory(handoverDirectory);
        string baseName = HandoverLedger.BuildUniqueBaseName(handoverDirectory, record);
        string docxPath = PathSecurity.SafeCombine(handoverDirectory, baseName + ".docx");

        using (var fs = new FileStream(docxPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            fs.Write(filled);
        }

        string recordPath;
        try
        {
            recordPath = HandoverLedger.SaveRecord(handoverDirectory, record, baseName);
        }
        catch
        {
            // A form without its record would be invisible to analytics; do not leave half a result behind.
            try { File.Delete(docxPath); } catch (IOException) { /* best effort */ }
            throw;
        }

        return new HandoverFormResult { DocxPath = docxPath, RecordPath = recordPath, Record = record };
    }
}
