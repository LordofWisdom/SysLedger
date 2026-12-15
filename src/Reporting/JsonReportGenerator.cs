using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ITDeviceReporting.Core.Interfaces;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.Reporting;

/// <summary>
/// Exports a schema-versioned, machine-readable JSON snapshot of FullDeviceReport
/// for CMDB ingestion, automation pipelines, and in-app two-report diffing.
/// </summary>
public sealed class JsonReportGenerator : IReportGenerator
{
    public const int CurrentSchemaVersion = 1;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public string Extension => ".json";

    public string Generate(FullDeviceReport report, ILocalizer loc, string outputFilePath)
    {
        FullDeviceReport payload = report.IsMasked ? CloneWithRedactedPaths(report) : report;
        var envelope = new JsonReportEnvelope
        {
            SchemaVersion = CurrentSchemaVersion,
            ExportedAt = DateTimeOffset.Now,
            Report = payload
        };

        string json = JsonSerializer.Serialize(envelope, SerializerOptions);
        PathSecurity.AtomicWriteAllText(outputFilePath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return outputFilePath;
    }

    /// <summary>
    /// Preserves schemaVersion=1 and ReportDiffService compatibility while removing local user-profile
    /// file system paths from masked JSON exports without mutating the live FullDeviceReport used by the UI/Archive.
    /// </summary>
    private static FullDeviceReport CloneWithRedactedPaths(FullDeviceReport source) => new()
    {
        AppVersion = source.AppVersion,
        IsMasked = source.IsMasked,
        SoftwareScanEnabled = source.SoftwareScanEnabled,
        Mode = source.Mode,
        LanguageCode = source.LanguageCode,
        GeneratedAt = source.GeneratedAt,
        IsAdministrator = source.IsAdministrator,
        ComputerName = source.ComputerName,
        TargetUser = source.TargetUser,
        Handover = source.Handover,
        Core = source.Core,
        Peripherals = source.Peripherals,
        Telemetry = source.Telemetry,
        Health = source.Health,
        Warnings = source.Warnings,
        Files = new ReportOutputFiles
        {
            ReportId = source.Files.ReportId,
            BaseFileName = source.Files.BaseFileName,
            OutputDirectory = string.Empty,
            HtmlPath = string.IsNullOrWhiteSpace(source.Files.HtmlPath) ? string.Empty : Path.GetFileName(source.Files.HtmlPath),
            PdfPath = string.IsNullOrWhiteSpace(source.Files.PdfPath) ? string.Empty : Path.GetFileName(source.Files.PdfPath),
            PdfSkippedReason = source.Files.PdfSkippedReason,
            DocxPath = string.IsNullOrWhiteSpace(source.Files.DocxPath) ? string.Empty : Path.GetFileName(source.Files.DocxPath),
            CsvPath = string.IsNullOrWhiteSpace(source.Files.CsvPath) ? string.Empty : Path.GetFileName(source.Files.CsvPath),
            JsonPath = string.IsNullOrWhiteSpace(source.Files.JsonPath) ? string.Empty : Path.GetFileName(source.Files.JsonPath)
        }
    };

    private sealed class JsonReportEnvelope
    {
        public int SchemaVersion { get; init; }
        public DateTimeOffset ExportedAt { get; init; }
        public required FullDeviceReport Report { get; init; }
    }
}
