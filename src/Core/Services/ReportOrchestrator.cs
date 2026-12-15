using ITDeviceReporting.Core.Interfaces;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.Core.Services;

/// <summary>
/// Coordinates asynchronous read-only data collection, health evaluation, HTML/PDF/JSON/DOCX/CSV generation,
/// and optional persistent Report Archive registration.
/// </summary>
public sealed class ReportOrchestrator
{
    private readonly ICoreInventoryCollector _coreCollector;
    private readonly IPeripheralCollector _peripheralCollector;
    private readonly IHealthTelemetryCollector _telemetryCollector;
    private readonly HealthEvaluator _evaluator;
    private readonly IReportGenerator _htmlGenerator;
    private readonly IReportGenerator _docxGenerator;
    private readonly IReportGenerator _csvGenerator;
    private readonly IReportGenerator? _pdfGenerator;
    private readonly IReportGenerator? _jsonGenerator;
    private readonly ReportArchiveService _archiveService = new();

    public ReportOrchestrator(
        ICoreInventoryCollector coreCollector,
        IPeripheralCollector peripheralCollector,
        IHealthTelemetryCollector telemetryCollector,
        HealthEvaluator evaluator,
        IReportGenerator htmlGenerator,
        IReportGenerator docxGenerator,
        IReportGenerator csvGenerator,
        IReportGenerator? pdfGenerator = null,
        IReportGenerator? jsonGenerator = null)
    {
        _coreCollector = coreCollector;
        _peripheralCollector = peripheralCollector;
        _telemetryCollector = telemetryCollector;
        _evaluator = evaluator;
        _htmlGenerator = htmlGenerator;
        _docxGenerator = docxGenerator;
        _csvGenerator = csvGenerator;
        _pdfGenerator = pdfGenerator;
        _jsonGenerator = jsonGenerator;
    }

    public async Task<FullDeviceReport> RunAsync(
        ReportOptions options,
        ILocalizer localizer,
        IProgress<ReportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        localizer.SetLanguage(options.LanguageCode);
        bool isAdvanced = options.Mode == ReportMode.Advanced;
        bool isOnePage = options.Mode == ReportMode.OnePageSummary;
        bool generateDocx = !isOnePage && options.IncludeDocx;
        bool generatePdf = _pdfGenerator is not null;
        bool generateJson = _jsonGenerator is not null;

        int totalSteps = 2 // init + core
            + (isAdvanced ? 3 : 0) // peripherals + telemetry + evaluate
            + 1 // html
            + (generatePdf ? 1 : 0)
            + (generateDocx ? 1 : 0)
            + 1 // csv
            + (generateJson ? 1 : 0);
        int step = 0;

        void ReportStep(string msgKey, CollectionWarning? latestWarning = null)
        {
            step++;
            progress?.Report(new ReportProgress
            {
                CurrentStep = Math.Min(step, totalSteps),
                TotalSteps = totalSteps,
                StepMessage = localizer.Get(msgKey),
                LatestWarning = latestWarning
            });
        }

        ReportStep("progress.step.init");
        string outputDir = PathSecurity.ValidateOutputDirectory(options.OutputDirectory);
        if (options.UseStructuredArchive)
        {
            ReportArchiveService.EnsureStructure(outputDir);
        }

        DateTimeOffset now = DateTimeOffset.Now;

        var report = new FullDeviceReport
        {
            Mode = options.Mode,
            LanguageCode = localizer.LanguageCode,
            GeneratedAt = now,
            IsAdministrator = options.IsAdministrator,
            SoftwareScanEnabled = options.IncludeInstalledSoftware,
            ComputerName = string.IsNullOrWhiteSpace(options.ComputerName) ? Environment.MachineName : options.ComputerName,
            TargetUser = options.TargetUser,
            Handover = options.Handover is { HasAnyValue: true } ? options.Handover : null
        };

        cancellationToken.ThrowIfCancellationRequested();

        // Core Inventory (+ optional installed software when enabled)
        ReportStep("progress.step.core");
        report.Core = await _coreCollector.CollectAsync(options, localizer, report.Warnings, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(report.Core.ComputerName))
        {
            report.ComputerName = report.Core.ComputerName;
        }
        if (!string.IsNullOrWhiteSpace(report.Core.ActiveUser))
        {
            report.TargetUser = report.Core.ActiveUser;
        }

        if (isAdvanced)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReportStep("progress.step.peripherals");
            report.Peripherals = await _peripheralCollector.CollectAsync(options, localizer, report.Warnings, cancellationToken).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();
            ReportStep("progress.step.telemetry");
            report.Telemetry = await _telemetryCollector.CollectAsync(report.Core, options, localizer, report.Warnings, cancellationToken).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();
            ReportStep("progress.step.evaluate");
            report.Health = _evaluator.Evaluate(report.Core, report.Telemetry, options.IsAdministrator, localizer);
        }

        if (options.MaskSensitiveData)
        {
            SensitiveDataMasker.Apply(report);
        }

        string prefix = options.Mode switch
        {
            ReportMode.Advanced => localizer.Get("report.filePrefix.advanced"),
            ReportMode.OnePageSummary => localizer.Get("report.filePrefix.onePage"),
            _ => localizer.Get("report.filePrefix.standard")
        };

        string htmlDir = options.UseStructuredArchive ? ReportArchiveService.GetHtmlDirectory(outputDir) : outputDir;
        string pdfDir = options.UseStructuredArchive ? ReportArchiveService.GetPdfDirectory(outputDir) : outputDir;
        string archiveDir = options.UseStructuredArchive ? ReportArchiveService.GetArchiveDirectory(outputDir) : outputDir;

        string baseName = PathSecurity.BuildUniqueBaseName(htmlDir, report.ComputerName, prefix, now);
        string htmlPath = PathSecurity.SafeCombine(htmlDir, baseName + ".html");
        string pdfPath = PathSecurity.SafeCombine(pdfDir, baseName + ".pdf");
        string docxPath = generateDocx ? PathSecurity.SafeCombine(archiveDir, baseName + ".docx") : string.Empty;
        string csvPath = PathSecurity.SafeCombine(archiveDir, baseName + ".csv");
        string jsonPath = generateJson ? PathSecurity.SafeCombine(archiveDir, baseName + ".json") : string.Empty;

        // Pre-populate Files so HTML/PDF/JSON see consistent BaseFileName
        report.Files = new ReportOutputFiles
        {
            ReportId = Guid.NewGuid().ToString("N")[..12],
            OutputDirectory = outputDir,
            BaseFileName = baseName,
            HtmlPath = htmlPath
        };

        cancellationToken.ThrowIfCancellationRequested();
        ReportStep("progress.step.html");
        _htmlGenerator.Generate(report, localizer, htmlPath);

        string generatedPdfPath = string.Empty;
        string pdfSkippedReason = string.Empty;
        if (_pdfGenerator is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReportStep("progress.step.pdf");
            try
            {
                generatedPdfPath = await Task.Run(() => _pdfGenerator.Generate(report, localizer, pdfPath), cancellationToken).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(generatedPdfPath))
                {
                    pdfSkippedReason = localizer.Get("result.pdfUnavailableNotice");
                    report.Warnings.Add(new CollectionWarning
                    {
                        Category = "PDF",
                        FieldName = "PdfExport",
                        Reason = pdfSkippedReason
                    });
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (FileNotFoundException ex)
            {
                pdfSkippedReason = localizer.Get("result.pdfUnavailableNotice");
                report.Warnings.Add(new CollectionWarning
                {
                    Category = "PDF",
                    FieldName = "PdfExport",
                    Reason = ex.Message
                });
            }
            catch (Exception ex)
            {
                pdfSkippedReason = localizer.Get("result.pdfRenderFailedNotice");
                report.Warnings.Add(new CollectionWarning
                {
                    Category = "PDF",
                    FieldName = "PdfExport",
                    Reason = ex.Message
                });
            }
        }

        if (generateDocx)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReportStep("progress.step.docx");
            _docxGenerator.Generate(report, localizer, docxPath);
        }

        cancellationToken.ThrowIfCancellationRequested();
        ReportStep("progress.step.csv");
        _csvGenerator.Generate(report, localizer, csvPath);

        report.Files.PdfPath = generatedPdfPath;
        report.Files.PdfSkippedReason = pdfSkippedReason;
        report.Files.DocxPath = docxPath;
        report.Files.CsvPath = csvPath;
        report.Files.JsonPath = jsonPath;

        if (_jsonGenerator is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReportStep("progress.step.json");
            _jsonGenerator.Generate(report, localizer, jsonPath);
        }

        if (options.UseStructuredArchive)
        {
            _archiveService.RegisterReport(outputDir, report);
        }

        progress?.Report(new ReportProgress
        {
            CurrentStep = totalSteps,
            TotalSteps = totalSteps,
            StepMessage = localizer.Get("progress.step.done")
        });

        return report;
    }
}
