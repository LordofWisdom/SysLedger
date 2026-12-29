using System.Diagnostics;
using ITDeviceReporting.Core.Handover;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.DataCollection;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;

namespace ITDeviceReporting.App.ViewModels;

/// <summary>Makes one report with the collectors and writers of the program.</summary>
internal static class ReportRunner
{
    public static async Task<FullDeviceReport> RunAsync(ReportOptions options, ILocalizer loc, IProgress<ReportProgress> progress, CancellationToken token)
    {
        var wmi = new WmiClient(App.Logger);
        var watch = Stopwatch.StartNew();
        var html = new HtmlReportGenerator();
        var orchestrator = new ReportOrchestrator(
            new WindowsCoreInventoryCollector(wmi),
            new WindowsPeripheralCollector(wmi),
            new WindowsHealthTelemetryCollector(wmi),
            new HealthEvaluator(),
            html,
            new DocxReportGenerator(),
            new CsvReportGenerator(),
            new PdfReportGenerator(html),
            new JsonReportGenerator(),
            App.Logger);
        try
        {
            App.Logger.Info("ReportGeneration", $"Starting report generation (Mode={options.Mode}, Lang={options.LanguageCode}, Admin={options.IsAdministrator}, Docx={options.IncludeDocx}, Software={options.IncludeInstalledSoftware}).");
            FullDeviceReport report = await orchestrator.RunAsync(options, loc, progress, token);
            foreach (CollectionWarning warning in report.Warnings.Where(w => w.Category.Equals("PDF", StringComparison.OrdinalIgnoreCase)))
            {
                App.Logger.Warning("PdfExport", $"{warning.FieldName}: {warning.Reason}");
            }

            App.Logger.RecordMetric($"ReportGeneration:{options.Mode}", watch.ElapsedMilliseconds, succeeded: true, context: $"Warnings={report.Warnings.Count}");
            App.Logger.Info("ReportGeneration", $"Report generation completed successfully (Warnings={report.Warnings.Count}).", eventId: "REPORT_GEN_OK");
            return report;
        }
        finally
        {
            wmi.ClearCache();
        }
    }
}

/// <summary>The optional signature details of a report. They are never saved with the settings.</summary>
public sealed class HandoverFields : Observable
{
    private string _condition = string.Empty;
    private string _technician = string.Empty;
    private string _asset = string.Empty;
    private string _receiver = string.Empty;
    private string _notes = string.Empty;

    public IReadOnlyList<KeyValuePair<string, string>> Conditions { get; private set; } = [];

    public string Condition
    {
        get => _condition;
        set => Set(ref _condition, value ?? string.Empty);
    }

    public string Technician
    {
        get => _technician;
        set => Set(ref _technician, value);
    }

    public string Asset
    {
        get => _asset;
        set => Set(ref _asset, value);
    }

    public string Receiver
    {
        get => _receiver;
        set => Set(ref _receiver, value);
    }

    public string Notes
    {
        get => _notes;
        set => Set(ref _notes, value);
    }

    public bool HasValues => ToMetadata() is not null;

    public CorporateHandoverMetadata? ToMetadata()
    {
        var metadata = new CorporateHandoverMetadata
        {
            PhysicalCondition = Condition,
            TechnicianName = Technician.Trim(),
            AssetTag = Asset.Trim(),
            AssignedTo = Receiver.Trim(),
            Notes = Notes.Trim(),
        };
        return metadata.HasAnyValue ? metadata : null;
    }

    public void Clear()
    {
        _condition = _technician = _asset = _receiver = _notes = string.Empty;
        Changed(string.Empty);
    }

    internal void Translate(ILocalizer loc)
    {
        string condition = _condition;
        Conditions =
        [
            new(string.Empty, loc.Get("handover.condition.unspecified")),
            new("Good", loc.Get("handover.condition.good")),
            new("MinorWear", loc.Get("handover.condition.minorWear")),
            new("Damaged", loc.Get("handover.condition.damaged")),
        ];
        Changed(nameof(Conditions));
        _condition = condition;
        Changed(nameof(Condition));
    }
}
