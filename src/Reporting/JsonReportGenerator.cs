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
        var envelope = new JsonReportEnvelope
        {
            SchemaVersion = CurrentSchemaVersion,
            ExportedAt = DateTimeOffset.Now,
            Report = report
        };

        string json = JsonSerializer.Serialize(envelope, SerializerOptions);
        PathSecurity.AtomicWriteAllText(outputFilePath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return outputFilePath;
    }

    private sealed class JsonReportEnvelope
    {
        public int SchemaVersion { get; init; }
        public DateTimeOffset ExportedAt { get; init; }
        public required FullDeviceReport Report { get; init; }
    }
}
