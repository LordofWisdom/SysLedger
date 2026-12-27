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
    private readonly ReportArchiveService _archiveService;
    private readonly SafeDiagnosticLogger? _logger;

    /// <summary>
    /// Executes a report pipeline stage while recording its duration and outcome to the optional diagnostic logger
    /// (Developer Mode / Diagnostic Export). Exceptions are logged and rethrown unchanged.
    /// </summary>
    private async Task<T> TimeStageAsync<T>(string stage, string correlationId, Func<Task<T>> action)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            T result = await action().ConfigureAwait(false);
            sw.Stop();
            _logger?.RecordMetric($"ReportStage:{stage}", sw.ElapsedMilliseconds, succeeded: true, correlationId: correlationId);
            return result;
        }
        catch (OperationCanceledException)
        {
            sw.Stop();
            _logger?.RecordMetric($"ReportStage:{stage}", sw.ElapsedMilliseconds, succeeded: false, context: "Canceled", correlationId: correlationId);
            throw;
        }
        catch (Exception ex)
        {
            sw.Stop();
            _logger?.RecordMetric($"ReportStage:{stage}", sw.ElapsedMilliseconds, succeeded: false, context: ex.GetType().Name, correlationId: correlationId);
            _logger?.Error("ReportGeneration", $"Report stage '{stage}' failed.", ex, "REPORT_STAGE_FAILED", stage, correlationId);
            throw;
        }
    }

    private Task<bool> TimeStage(string stage, string correlationId, Action action) =>
        TimeStageAsync<bool>(stage, correlationId, () =>
        {
            action();
            return Task.FromResult(true);
        });

    public ReportOrchestrator(
        ICoreInventoryCollector coreCollector,
        IPeripheralCollector peripheralCollector,
        IHealthTelemetryCollector telemetryCollector,
        HealthEvaluator evaluator,
        IReportGenerator htmlGenerator,
        IReportGenerator docxGenerator,
        IReportGenerator csvGenerator,
        IReportGenerator? pdfGenerator = null,
        IReportGenerator? jsonGenerator = null,
        SafeDiagnosticLogger? logger = null)
    {
        _logger = logger;
        _archiveService = new ReportArchiveService(logger);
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
        using IDisposable culture = ReportCulture.Use(localizer);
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

        string runCorrelationId = SafeDiagnosticLogger.NewCorrelationId();
        _logger?.Info("ReportGeneration", $"Report pipeline started (Mode={options.Mode}).", "REPORT_PIPELINE_START", $"Mode={options.Mode}", runCorrelationId);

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
        report.Core = await TimeStageAsync("CoreInventory", runCorrelationId,
            () => _coreCollector.CollectAsync(options, localizer, report.Warnings, cancellationToken)).ConfigureAwait(false);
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
            report.Peripherals = await TimeStageAsync("Peripherals", runCorrelationId,
                () => _peripheralCollector.CollectAsync(options, localizer, report.Warnings, cancellationToken)).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();
            ReportStep("progress.step.telemetry");
            report.Telemetry = await TimeStageAsync("HealthTelemetry", runCorrelationId,
                () => _telemetryCollector.CollectAsync(report.Core, options, localizer, report.Warnings, cancellationToken)).ConfigureAwait(false);
        }

        // Apply sensitive data masking BEFORE health evaluation so finding/factor strings never capture raw IPs or identifiers
        Func<string?, string> maskLateText = static text => text ?? string.Empty;
        if (options.MaskSensitiveData)
        {
            byte[] aliasKey = options.MaskAliasKey ?? MaskAliasKeyStore.GetOrCreate();
            // Built from the unmasked values: errors while writing the files come after masking and can name a path.
            maskLateText = SensitiveDataMasker.CreateFreeTextRedactor(report, aliasKey);
            SensitiveDataMasker.Apply(report, aliasKey);
        }

        if (isAdvanced && report.Telemetry is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReportStep("progress.step.evaluate");
            HealthTelemetryData telemetry = report.Telemetry;
            report.Health = await TimeStageAsync("HealthEvaluation", runCorrelationId,
                () => Task.FromResult(_evaluator.Evaluate(report.Core, telemetry, options.IsAdministrator, localizer))).ConfigureAwait(false);
        }

        if (options.MaskSensitiveData)
        {
            SensitiveDataMasker.MaskPostEvaluation(report);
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

        string baseName = PathSecurity.BuildUniqueBaseName(htmlDir, report.ComputerName, prefix, now, pdfDir, archiveDir);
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
        await TimeStage("HtmlExport", runCorrelationId, () => _htmlGenerator.Generate(report, localizer, htmlPath)).ConfigureAwait(false);

        string generatedPdfPath = string.Empty;
        string pdfSkippedReason = string.Empty;
        if (_pdfGenerator is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReportStep("progress.step.pdf");
            var pdfSw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                generatedPdfPath = await Task.Run(() => _pdfGenerator.Generate(report, localizer, pdfPath), cancellationToken).ConfigureAwait(false);
                pdfSw.Stop();
                _logger?.RecordMetric("ReportStage:PdfExport", pdfSw.ElapsedMilliseconds, succeeded: !string.IsNullOrWhiteSpace(generatedPdfPath), correlationId: runCorrelationId);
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
            catch (Exception ex)
            {
                pdfSw.Stop();
                _logger?.RecordMetric("ReportStage:PdfExport", pdfSw.ElapsedMilliseconds, succeeded: false, context: ex.GetType().Name, correlationId: runCorrelationId);
                _logger?.Error("PdfExport", "PDF rendering failed; HTML/JSON/CSV outputs remain available.", ex, "PDF_RENDER_FAILED", null, runCorrelationId);
                string reason = maskLateText(ex.Message);
                pdfSkippedReason = $"{localizer.Get("result.pdfRenderFailedNotice")} ({reason})";
                report.Warnings.Add(new CollectionWarning
                {
                    Category = "PDF",
                    FieldName = "PdfExport",
                    Reason = reason
                });
            }
        }

        if (generateDocx)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReportStep("progress.step.docx");
            await TimeStage("DocxExport", runCorrelationId, () => _docxGenerator.Generate(report, localizer, docxPath)).ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
        ReportStep("progress.step.csv");
        await TimeStage("CsvExport", runCorrelationId, () => _csvGenerator.Generate(report, localizer, csvPath)).ConfigureAwait(false);

        report.Files.PdfPath = generatedPdfPath;
        report.Files.PdfSkippedReason = pdfSkippedReason;
        report.Files.DocxPath = docxPath;
        report.Files.CsvPath = csvPath;
        report.Files.JsonPath = jsonPath;

        if (_jsonGenerator is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReportStep("progress.step.json");
            await TimeStage("JsonExport", runCorrelationId, () => _jsonGenerator.Generate(report, localizer, jsonPath)).ConfigureAwait(false);
        }

        if (options.UseStructuredArchive)
        {
            _archiveService.RegisterReport(outputDir, report);
        }

        _logger?.Info("ReportGeneration", $"Report pipeline completed (Warnings={report.Warnings.Count}).", "REPORT_PIPELINE_OK", $"Mode={options.Mode}", runCorrelationId);

        progress?.Report(new ReportProgress
        {
            CurrentStep = totalSteps,
            TotalSteps = totalSteps,
            StepMessage = localizer.Get("progress.step.done")
        });

        return report;
    }
}
