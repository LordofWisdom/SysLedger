using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.Core.Services;

public sealed class DiagnosticExportRequest
{
    public required string OutputDirectory { get; init; }
    public string AppVersion { get; init; } = ITDeviceReporting.Core.AppInfo.Version;
    public string LanguageCode { get; init; } = "en-US";
    public bool IsAdministrator { get; init; }

    /// <summary>The program ran under another account than the person signed in to Windows, for example after an administrator password was typed.</summary>
    public bool RunsAsOtherAccount { get; init; }
    public bool RedactSensitiveData { get; init; } = true;
    public bool DeveloperModeEnabled { get; init; }
    public bool VerboseLoggingEnabled { get; init; }
    public Dictionary<string, object?> ConfigurationSummary { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public FullDeviceReport? Report { get; init; }
    public required SafeDiagnosticLogger Logger { get; init; }
    public List<ReportGenerationStatusRecord> RecentReportStatuses { get; init; } = [];

    /// <summary>
    /// Key for the HOST-xxxxxx computer-name alias. When null and redaction is on, the per-installation
    /// key from MaskAliasKeyStore is used, so the package matches masked reports from the same installation.
    /// Intended for tests.
    /// </summary>
    public byte[]? MaskAliasKey { get; init; }
}

public sealed class ReportGenerationStatusRecord
{
    public string ReportId { get; init; } = string.Empty;
    public string Mode { get; init; } = string.Empty;
    public DateTimeOffset GeneratedAt { get; init; }
    public bool HasHtml { get; init; }
    public bool HasPdf { get; init; }
    public bool HasJson { get; init; }
    public bool HasCsv { get; init; }
    public bool HasDocx { get; init; }
    public int WarningCount { get; init; }
    public string PdfSkippedReason { get; init; } = string.Empty;
}

public sealed class DiagnosticManifestEntry
{
    public string Path { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
    public string Sha256 { get; init; } = string.Empty;
    public string ContentType { get; init; } = string.Empty;
}

public sealed class DiagnosticExportResult
{
    public string ZipFilePath { get; init; } = string.Empty;
    public DateTimeOffset ExportedAt { get; init; } = DateTimeOffset.Now;
    public bool Redacted { get; init; }
    public int FileCount { get; init; }
    public long TotalUncompressedBytes { get; init; }
    public long ZipSizeBytes { get; init; }
    public List<DiagnosticManifestEntry> Entries { get; init; } = [];
}

/// <summary>
/// Builds standardized, self-contained, AI-analysis-ready diagnostic ZIP packages
/// (SysLedger_Diagnostic_YYYYMMDD_HHMMSS.zip) with default PII/network/credential redaction,
/// SHA-256 manifest, structured JSON/CSV/TXT artifacts, and a 14-section DEVELOPER_SUMMARY.md.
/// </summary>
public sealed class DiagnosticPackageService
{
    public const int SchemaVersion = 1;

    private static readonly JsonSerializerOptions PrettyJson = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly JsonSerializerOptions CompactJson = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public static IReadOnlyList<string> GetPackagePreviewContents() =>
    [
        "DEVELOPER_SUMMARY.md (14-section technical & AI-ready summary)",
        "diagnostics/logs/ (app.log, events.jsonl)",
        "diagnostics/errors/ (error_summary.json, errors.txt)",
        "diagnostics/exceptions/ (exceptions.json)",
        "diagnostics/performance/ (metrics.json)",
        "diagnostics/wmi/ (wmi_diagnostics.json)",
        "system/ (operating_system.json, hardware_summary.json, environment.json, device_identity.json)",
        "inventory/ (hardware_inventory.json, software_inventory.json/.csv, network_inventory.json/.csv)",
        "application/ (app_version.json, configuration_summary.json, feature_status.json, collection_results.json)",
        "reports/ (report_generation_status.json)",
        "metadata/ (diagnostic_manifest.json, export_summary.json)"
    ];

    public DiagnosticExportResult Export(DiagnosticExportRequest request)
    {
        string targetDir = PathSecurity.ValidateOutputDirectory(request.OutputDirectory);
        DateTimeOffset now = DateTimeOffset.Now;
        string fileName = FormattableString.Invariant($"SysLedger_Diagnostic_{now:yyyyMMdd_HHmmss}.zip");
        string finalZipPath = PathSecurity.SafeCombine(targetDir, fileName);

        // Ensure uniqueness if exported twice within the same second
        int suffix = 1;
        while (File.Exists(finalZipPath))
        {
            finalZipPath = PathSecurity.SafeCombine(targetDir, FormattableString.Invariant($"SysLedger_Diagnostic_{now:yyyyMMdd_HHmmss}_{suffix++}.zip"));
        }

        // Prepare sanitized deep-cloned report payload so live UI report is never mutated
        byte[]? aliasKey = request.RedactSensitiveData
            ? request.MaskAliasKey ?? MaskAliasKeyStore.GetOrCreate()
            : null;
        FullDeviceReport? report = PrepareReportCopy(request.Report, aliasKey);
        // Log and exception text can mention the computer, domain or tenant name (UNC paths, WMI errors).
        Func<string?, string>? identityRedactor = aliasKey is null
            ? null
            : SensitiveDataMasker.CreateFreeTextRedactor(request.Report, aliasKey);
        DiagnosticSnapshot snap = request.Logger.GetSnapshot();

        string RedactStr(string? s)
        {
            string safe = SafeDiagnosticLogger.SanitizeText(s);
            return identityRedactor is null ? safe : identityRedactor(safe);
        }

        string RedactMultiline(string? s)
        {
            string safe = SafeDiagnosticLogger.SanitizeMultilineLog(s);
            return identityRedactor is null ? safe : identityRedactor(safe);
        }

        List<DiagnosticLogEvent> safeEvents = snap.Events.Select(e => new DiagnosticLogEvent
        {
            Timestamp = e.Timestamp,
            Level = e.Level,
            Module = e.Module,
            EventId = e.EventId,
            ErrorCode = e.ErrorCode,
            Message = RedactStr(e.Message),
            ExceptionType = e.ExceptionType,
            ExceptionMessage = RedactStr(e.ExceptionMessage),
            StackTrace = RedactMultiline(e.StackTrace),
            OperationContext = RedactStr(e.OperationContext),
            CorrelationId = e.CorrelationId
        }).ToList();

        List<DiagnosticWmiRecord> safeWmi = snap.WmiQueries.Select(w => new DiagnosticWmiRecord
        {
            Timestamp = w.Timestamp,
            Namespace = w.Namespace,
            Query = w.Query,
            Category = w.Category,
            FieldName = w.FieldName,
            Succeeded = w.Succeeded,
            DurationMs = w.DurationMs,
            RowCount = w.RowCount,
            ErrorCode = w.ErrorCode,
            ErrorMessage = RedactStr(w.ErrorMessage),
            CorrelationId = w.CorrelationId
        }).ToList();

        List<DiagnosticLogEvent> errorsAndWarnings = safeEvents
            .Where(e => e.Level.Equals("ERROR", StringComparison.OrdinalIgnoreCase) ||
                        e.Level.Equals("WARN", StringComparison.OrdinalIgnoreCase))
            .ToList();

        List<DiagnosticLogEvent> exceptionEvents = safeEvents
            .Where(e => !string.IsNullOrWhiteSpace(e.ExceptionType))
            .ToList();

        var recurringErrors = errorsAndWarnings
            .GroupBy(e => $"{e.Level}|{e.Module}|{e.EventId}|{e.ErrorCode}|{NormalizeRecurringMessage(e.Message)}", StringComparer.OrdinalIgnoreCase)
            .Select(g => new
            {
                Level = g.First().Level,
                Module = g.First().Module,
                EventId = g.First().EventId,
                ErrorCode = g.First().ErrorCode,
                SampleMessage = g.First().Message,
                Count = g.Count(),
                FirstSeen = g.Min(x => x.Timestamp),
                LastSeen = g.Max(x => x.Timestamp)
            })
            .OrderByDescending(x => x.Count)
            .ThenBy(x => x.Module, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var filePayloads = new List<(string EntryPath, string Content, string ContentType)>();

        // 1. /diagnostics/*
        string rawLogTail = request.Logger.ReadRecentLogText();
        string safeAppLog = string.IsNullOrWhiteSpace(rawLogTail)
            ? $"# No prior app.log entries found on disk at export time ({now:O}).{Environment.NewLine}"
            : RedactMultiline(rawLogTail);
        filePayloads.Add(("diagnostics/logs/app.log", safeAppLog, "text/plain"));

        var jsonlSb = new StringBuilder();
        foreach (DiagnosticLogEvent ev in safeEvents)
        {
            jsonlSb.AppendLine(JsonSerializer.Serialize(ev, CompactJson));
        }
        filePayloads.Add(("diagnostics/logs/events.jsonl", jsonlSb.ToString(), "application/x-ndjson"));

        filePayloads.Add((
            "diagnostics/errors/error_summary.json",
            JsonSerializer.Serialize(new
            {
                totalErrors = safeEvents.Count(e => e.Level == "ERROR"),
                totalWarnings = safeEvents.Count(e => e.Level == "WARN"),
                collectionWarnings = report?.Warnings.Count ?? 0,
                recurringGroups = recurringErrors
            }, PrettyJson),
            "application/json"));

        filePayloads.Add(("diagnostics/errors/errors.txt", BuildErrorsTxt(errorsAndWarnings, report), "text/plain"));
        filePayloads.Add(("diagnostics/exceptions/exceptions.json", JsonSerializer.Serialize(exceptionEvents, PrettyJson), "application/json"));
        filePayloads.Add(("diagnostics/performance/metrics.json", JsonSerializer.Serialize(snap.Metrics, PrettyJson), "application/json"));
        filePayloads.Add(("diagnostics/wmi/wmi_diagnostics.json", JsonSerializer.Serialize(new
        {
            totalQueries = safeWmi.Count,
            succeededCount = safeWmi.Count(w => w.Succeeded),
            failedCount = safeWmi.Count(w => !w.Succeeded),
            totalDurationMs = safeWmi.Sum(w => w.DurationMs),
            queries = safeWmi
        }, PrettyJson), "application/json"));

        // 2. /system/*
        CoreInventoryData? core = report?.Core;
        filePayloads.Add(("system/operating_system.json", JsonSerializer.Serialize(new
        {
            osCaption = core?.OsCaption ?? RuntimeInformation.OSDescription,
            osArchitecture = core?.OsArchitecture ?? RuntimeInformation.OSArchitecture.ToString(),
            osDisplayVersion = core?.OsDisplayVersion ?? string.Empty,
            osVersion = core?.OsVersion ?? Environment.OSVersion.Version.ToString(),
            osBuildNumber = core?.OsBuildNumber ?? Environment.OSVersion.Version.Build.ToString(CultureInfo.InvariantCulture),
            osInstallDate = core?.OsInstallDate ?? string.Empty,
            lastBootText = core?.LastBootText ?? string.Empty,
            uptimeText = core?.UptimeText ?? string.Empty,
            licenseStatus = core?.Security.LicenseText ?? string.Empty
        }, PrettyJson), "application/json"));

        filePayloads.Add(("system/hardware_summary.json", JsonSerializer.Serialize(new
        {
            deviceType = core?.DeviceType ?? string.Empty,
            hardwareBuildType = core?.HardwareBuildType ?? string.Empty,
            isVirtualMachine = core?.IsVirtualMachine ?? false,
            virtualizationPlatform = core?.VirtualizationPlatform ?? string.Empty,
            manufacturer = core?.Manufacturer ?? string.Empty,
            model = core?.Model ?? string.Empty,
            motherboard = core?.Motherboard ?? string.Empty,
            bios = core?.BiosSummary ?? string.Empty,
            cpu = core?.CpuSummary ?? string.Empty,
            ramTotal = core?.RamTotalSummary ?? string.Empty,
            gpu = core?.GpuSummary ?? string.Empty,
            storage = core?.StorageSummary ?? string.Empty,
            battery = core?.BatterySummary ?? string.Empty
        }, PrettyJson), "application/json"));

        filePayloads.Add(("system/environment.json", JsonSerializer.Serialize(new
        {
            dotnetVersion = RuntimeInformation.FrameworkDescription,
            processArchitecture = RuntimeInformation.ProcessArchitecture.ToString(),
            osArchitecture = RuntimeInformation.OSArchitecture.ToString(),
            is64BitOperatingSystem = Environment.Is64BitOperatingSystem,
            is64BitProcess = Environment.Is64BitProcess,
            processorCount = Environment.ProcessorCount,
            isAdministrator = request.IsAdministrator,
            runsAsOtherAccount = request.RunsAsOtherAccount,
            uiCulture = CultureInfo.CurrentUICulture.Name,
            systemCulture = CultureInfo.CurrentCulture.Name,
            sessionCorrelationId = snap.SessionCorrelationId,
            redacted = request.RedactSensitiveData
        }, PrettyJson), "application/json"));

        filePayloads.Add(("system/device_identity.json", JsonSerializer.Serialize(new
        {
            // When redacting, the report copy is already masked (HOST-xxxxxx alias); do not mask it twice.
            computerName = aliasKey is not null
                ? (string.IsNullOrWhiteSpace(core?.ComputerName)
                    ? SensitiveDataMasker.BuildHostAlias(Environment.MachineName, aliasKey)
                    : core.ComputerName)
                : (core?.ComputerName ?? Environment.MachineName),
            activeUser = core?.ActiveUser ?? (request.RedactSensitiveData ? "***" : string.Empty),
            manufacturer = core?.Manufacturer ?? string.Empty,
            model = core?.Model ?? string.Empty,
            systemSku = core?.SystemSku ?? string.Empty,
            systemUuid = core?.SystemUuid ?? string.Empty,
            serialNumber = core?.SerialNumber ?? string.Empty,
            serialVerification = core?.SerialVerification,
            joinStatus = new
            {
                text = core?.Security.JoinStatusText ?? string.Empty,
                isDomainJoined = core?.Security.IsDomainJoined ?? false,
                isEntraIdJoined = core?.Security.IsEntraIdJoined ?? false,
                isWorkplaceJoined = core?.Security.IsWorkplaceJoined ?? false,
                workplaceTenantName = core?.Security.WorkplaceTenantName ?? string.Empty
            }
        }, PrettyJson), "application/json"));

        // 3. /inventory/*
        filePayloads.Add(("inventory/hardware_inventory.json", JsonSerializer.Serialize(new
        {
            cpu = new
            {
                name = core?.CpuName ?? string.Empty,
                cores = core?.CpuCores ?? 0,
                logicalProcessors = core?.CpuLogicalProcessors ?? 0,
                maxClockMhz = core?.CpuMaxClockMhz ?? 0
            },
            ramModules = core?.RamModules ?? [],
            gpus = core?.Gpus ?? [],
            physicalDisks = core?.PhysicalDisks ?? [],
            logicalDisks = core?.LogicalDisks ?? [],
            battery = core?.Battery,
            fieldReliabilities = core?.FieldReliabilities ?? new Dictionary<string, DataReliability>()
        }, PrettyJson), "application/json"));

        List<InstalledSoftwareInfo> swList = core?.InstalledSoftware ?? [];
        SoftwareInventorySummary swSummary = SoftwareCategorizer.BuildSummary(swList);
        filePayloads.Add(("inventory/software_inventory.json", JsonSerializer.Serialize(new
        {
            scanEnabled = report?.SoftwareScanEnabled ?? false,
            summary = swSummary,
            applications = swList
        }, PrettyJson), "application/json"));
        filePayloads.Add(("inventory/software_inventory.csv", BuildSoftwareCsv(swList), "text/csv"));

        List<NetworkAdapterInfo> netList = core?.NetworkAdapters ?? [];
        filePayloads.Add(("inventory/network_inventory.json", JsonSerializer.Serialize(new
        {
            totalAdapters = netList.Count,
            connectedCount = netList.Count(a => a.IsUp),
            physicalCount = netList.Count(a => !a.IsVirtual && !a.IsVpn),
            vpnCount = netList.Count(a => a.IsVpn),
            virtualCount = netList.Count(a => a.IsVirtual && !a.IsVpn),
            adapters = netList
        }, PrettyJson), "application/json"));
        filePayloads.Add(("inventory/network_inventory.csv", BuildNetworkCsv(netList), "text/csv"));

        // 4. /application/*
        filePayloads.Add(("application/app_version.json", JsonSerializer.Serialize(new
        {
            product = "SysLedger",
            version = request.AppVersion,
            schemaVersion = SchemaVersion,
            languageCode = request.LanguageCode,
            exportedAt = now
        }, PrettyJson), "application/json"));

        filePayloads.Add(("application/configuration_summary.json", JsonSerializer.Serialize(request.ConfigurationSummary, PrettyJson), "application/json"));

        filePayloads.Add(("application/feature_status.json", JsonSerializer.Serialize(new
        {
            developerModeEnabled = request.DeveloperModeEnabled,
            verboseLoggingEnabled = request.VerboseLoggingEnabled,
            sensitiveDataRedaction = request.RedactSensitiveData,
            softwareScanIncluded = report?.SoftwareScanEnabled ?? false,
            peripheralsCollected = report?.Peripherals is not null,
            telemetryCollected = report?.Telemetry is not null,
            healthEvaluated = report?.Health is not null
        }, PrettyJson), "application/json"));

        filePayloads.Add(("application/collection_results.json", JsonSerializer.Serialize(new
        {
            warningsCount = report?.Warnings.Count ?? 0,
            warnings = report?.Warnings ?? [],
            securityPosture = core?.Security,
            healthScore = report?.Health?.OverallScore,
            dataCoverage = report?.Health?.DataCoverageSummary
        }, PrettyJson), "application/json"));

        // 5. /reports/*
        filePayloads.Add(("reports/report_generation_status.json", JsonSerializer.Serialize(new
        {
            recentReports = request.RecentReportStatuses
        }, PrettyJson), "application/json"));

        // 6. Root DEVELOPER_SUMMARY.md (14-section AI & developer technical report)
        string summaryMd = BuildDeveloperSummaryMarkdown(request, report, snap, safeEvents, safeWmi, swSummary, netList, now);
        filePayloads.Add(("DEVELOPER_SUMMARY.md", summaryMd, "text/markdown"));

        // 7. Compute SHA-256 manifest for every payload, then add /metadata/*
        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var manifestEntries = new List<DiagnosticManifestEntry>(filePayloads.Count + 2);
        long totalUncompressed = 0;

        foreach ((string path, string content, string ctype) in filePayloads)
        {
            byte[] bytes = utf8NoBom.GetBytes(content);
            totalUncompressed += bytes.Length;
            manifestEntries.Add(new DiagnosticManifestEntry
            {
                Path = path,
                SizeBytes = bytes.Length,
                Sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
                ContentType = ctype
            });
        }

        string exportSummaryJson = JsonSerializer.Serialize(new
        {
            packageFileName = Path.GetFileName(finalZipPath),
            exportedAt = now,
            appVersion = request.AppVersion,
            schemaVersion = SchemaVersion,
            redacted = request.RedactSensitiveData,
            sessionCorrelationId = snap.SessionCorrelationId,
            fileCount = manifestEntries.Count + 2,
            eventCount = safeEvents.Count,
            errorCount = safeEvents.Count(e => e.Level == "ERROR"),
            warningCount = safeEvents.Count(e => e.Level == "WARN"),
            wmiQueryCount = safeWmi.Count,
            wmiFailedCount = safeWmi.Count(w => !w.Succeeded),
            collectionWarningCount = report?.Warnings.Count ?? 0
        }, PrettyJson);

        byte[] exportSummaryBytes = utf8NoBom.GetBytes(exportSummaryJson);
        totalUncompressed += exportSummaryBytes.Length;
        manifestEntries.Add(new DiagnosticManifestEntry
        {
            Path = "metadata/export_summary.json",
            SizeBytes = exportSummaryBytes.Length,
            Sha256 = Convert.ToHexString(SHA256.HashData(exportSummaryBytes)).ToLowerInvariant(),
            ContentType = "application/json"
        });

        string manifestJson = JsonSerializer.Serialize(new
        {
            schemaVersion = SchemaVersion,
            product = "SysLedger",
            appVersion = request.AppVersion,
            exportedAt = now,
            redacted = request.RedactSensitiveData,
            files = manifestEntries
        }, PrettyJson);

        filePayloads.Add(("metadata/export_summary.json", exportSummaryJson, "application/json"));
        filePayloads.Add(("metadata/diagnostic_manifest.json", manifestJson, "application/json"));

        // Write ZIP atomically via temp file in destination directory
        string tempZipPath = Path.Combine(targetDir, $".{Path.GetFileName(finalZipPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var fs = new FileStream(tempZipPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create, leaveOpen: false, entryNameEncoding: utf8NoBom))
            {
                foreach ((string entryPath, string content, _) in filePayloads)
                {
                    ZipArchiveEntry entry = zip.CreateEntry(entryPath, CompressionLevel.Optimal);
                    using var writer = new StreamWriter(entry.Open(), utf8NoBom);
                    writer.Write(content);
                }
            }

            File.Move(tempZipPath, finalZipPath, overwrite: false);
        }
        catch
        {
            try { if (File.Exists(tempZipPath)) File.Delete(tempZipPath); } catch { /* ignore */ }
            throw;
        }

        long zipBytes = new FileInfo(finalZipPath).Length;
        request.Logger.Info(
            "DiagnosticExport",
            $"Diagnostic ZIP exported ({filePayloads.Count} files, {zipBytes} bytes, Redacted={request.RedactSensitiveData}).",
            eventId: "DIAG_EXPORT_OK");

        return new DiagnosticExportResult
        {
            ZipFilePath = finalZipPath,
            ExportedAt = now,
            Redacted = request.RedactSensitiveData,
            FileCount = filePayloads.Count,
            TotalUncompressedBytes = totalUncompressed,
            ZipSizeBytes = zipBytes,
            Entries = manifestEntries
        };
    }

    private static FullDeviceReport? PrepareReportCopy(FullDeviceReport? source, byte[]? aliasKey)
    {
        if (source is null) return null;
        // Deep-clone via JSON serialization so live report objects are never mutated
        string raw = JsonSerializer.Serialize(source, PrettyJson);
        FullDeviceReport? clone = JsonSerializer.Deserialize<FullDeviceReport>(raw, PrettyJson);
        if (clone is null) return null;

        if (aliasKey is not null && !clone.IsMasked)
        {
            SensitiveDataMasker.Apply(clone, aliasKey);
        }

        // Always strip absolute local paths from Files section inside diagnostic bundles
        clone.Files = new ReportOutputFiles
        {
            ReportId = clone.Files.ReportId,
            BaseFileName = clone.Files.BaseFileName,
            OutputDirectory = string.Empty,
            HtmlPath = string.IsNullOrWhiteSpace(clone.Files.HtmlPath) ? string.Empty : Path.GetFileName(clone.Files.HtmlPath),
            PdfPath = string.IsNullOrWhiteSpace(clone.Files.PdfPath) ? string.Empty : Path.GetFileName(clone.Files.PdfPath),
            PdfSkippedReason = clone.Files.PdfSkippedReason,
            DocxPath = string.IsNullOrWhiteSpace(clone.Files.DocxPath) ? string.Empty : Path.GetFileName(clone.Files.DocxPath),
            CsvPath = string.IsNullOrWhiteSpace(clone.Files.CsvPath) ? string.Empty : Path.GetFileName(clone.Files.CsvPath),
            JsonPath = string.IsNullOrWhiteSpace(clone.Files.JsonPath) ? string.Empty : Path.GetFileName(clone.Files.JsonPath)
        };

        return clone;
    }

    private static string BuildErrorsTxt(List<DiagnosticLogEvent> errorsAndWarnings, FullDeviceReport? report)
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== SysLedger Diagnostic Error & Warning Log ===");
        sb.AppendLine();
        if (errorsAndWarnings.Count == 0 && (report?.Warnings.Count ?? 0) == 0)
        {
            sb.AppendLine("No errors or warnings recorded in this session.");
            return sb.ToString();
        }

        if (errorsAndWarnings.Count > 0)
        {
            sb.AppendLine($"--- Application Log Events ({errorsAndWarnings.Count}) ---");
            foreach (DiagnosticLogEvent ev in errorsAndWarnings)
            {
                string codePart = string.IsNullOrWhiteSpace(ev.ErrorCode) ? string.Empty : $" [{ev.ErrorCode}]";
                sb.AppendLine($"{ev.Timestamp.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)} [{ev.Level}] [{ev.Module}] [{ev.EventId}]{codePart} [corr={ev.CorrelationId}] {ev.Message}");
                if (!string.IsNullOrWhiteSpace(ev.ExceptionType))
                {
                    sb.AppendLine($"  Exception: {ev.ExceptionType}: {ev.ExceptionMessage}");
                }
            }
            sb.AppendLine();
        }

        if (report is not null && report.Warnings.Count > 0)
        {
            sb.AppendLine($"--- Inventory Collection Warnings ({report.Warnings.Count}) ---");
            foreach (CollectionWarning w in report.Warnings)
            {
                sb.AppendLine($"{w.Timestamp.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)} [{w.Category}] {w.FieldName}: {w.Reason}");
            }
        }

        return sb.ToString();
    }

    private static string BuildSoftwareCsv(List<InstalledSoftwareInfo> software)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Name,Category,Version,Publisher,InstallDate,Architecture,Scope,InstallSource,InstallerType");
        foreach (InstalledSoftwareInfo app in software)
        {
            sb.AppendLine(string.Join(",", [
                SafeTextEncoder.CsvEscape(app.Name),
                SafeTextEncoder.CsvEscape(app.Category),
                SafeTextEncoder.CsvEscape(app.Version),
                SafeTextEncoder.CsvEscape(app.Publisher),
                SafeTextEncoder.CsvEscape(app.InstallDate),
                SafeTextEncoder.CsvEscape(app.Architecture),
                SafeTextEncoder.CsvEscape(app.Scope),
                SafeTextEncoder.CsvEscape(app.InstallSource),
                SafeTextEncoder.CsvEscape(app.InstallerType)
            ]));
        }
        return sb.ToString();
    }

    private static string BuildNetworkCsv(List<NetworkAdapterInfo> adapters)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Name,Description,Category,MediaKind,ConnectionStatus,IPv4,IPv6,SubnetMasks,MAC,Gateway,DNS,DHCP,LinkSpeed,VLAN");
        foreach (NetworkAdapterInfo n in adapters)
        {
            sb.AppendLine(string.Join(",", [
                SafeTextEncoder.CsvEscape(n.Name),
                SafeTextEncoder.CsvEscape(n.Description),
                SafeTextEncoder.CsvEscape(n.AdapterCategory),
                SafeTextEncoder.CsvEscape(n.MediaKind),
                SafeTextEncoder.CsvEscape(n.ConnectionStatus),
                SafeTextEncoder.CsvEscape(n.Ipv4Addresses),
                SafeTextEncoder.CsvEscape(n.Ipv6Addresses),
                SafeTextEncoder.CsvEscape(n.SubnetMasks),
                SafeTextEncoder.CsvEscape(n.MacAddress),
                SafeTextEncoder.CsvEscape(n.DefaultGateway),
                SafeTextEncoder.CsvEscape(n.DnsServers),
                SafeTextEncoder.CsvEscape(n.DhcpEnabled ? "Yes" : "No"),
                SafeTextEncoder.CsvEscape(n.LinkSpeed),
                SafeTextEncoder.CsvEscape(string.IsNullOrWhiteSpace(n.VlanId) ? "Not configured" : n.VlanId)
            ]));
        }
        return sb.ToString();
    }

    private static string BuildDeveloperSummaryMarkdown(
        DiagnosticExportRequest req,
        FullDeviceReport? report,
        DiagnosticSnapshot snap,
        List<DiagnosticLogEvent> safeEvents,
        List<DiagnosticWmiRecord> safeWmi,
        SoftwareInventorySummary swSummary,
        List<NetworkAdapterInfo> netList,
        DateTimeOffset now)
    {
        CoreInventoryData? c = report?.Core;
        var sb = new StringBuilder(4096);

        sb.AppendLine("# SysLedger Developer Diagnostic Summary");
        sb.AppendLine();
        sb.AppendLine($"> Exported: `{now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)}` | Session Correlation ID: `{snap.SessionCorrelationId}` | Sensitive Data Redacted: `{(req.RedactSensitiveData ? "Yes" : "No")}`");
        sb.AppendLine();

        // 1. Application Version
        sb.AppendLine("## 1. Application Version & Build Context");
        sb.AppendLine($"- **Application:** SysLedger `v{req.AppVersion}`");
        sb.AppendLine($"- **Diagnostic Schema Version:** `{SchemaVersion}`");
        sb.AppendLine($"- **UI / Report Language:** `{req.LanguageCode}`");
        sb.AppendLine($"- **Runtime:** `{RuntimeInformation.FrameworkDescription}` ({RuntimeInformation.ProcessArchitecture})");
        sb.AppendLine();

        // 2. Windows Version & Build
        sb.AppendLine("## 2. Windows Version & Build");
        sb.AppendLine($"- **OS Caption:** {OrNa(c?.OsCaption ?? RuntimeInformation.OSDescription)}");
        sb.AppendLine($"- **Display Version:** {OrNa(c?.OsDisplayVersion)}");
        sb.AppendLine($"- **Version / Build:** {OrNa(c?.OsVersion)} (Build `{OrNa(c?.OsBuildNumber)}`)");
        sb.AppendLine($"- **OS Architecture:** {OrNa(c?.OsArchitecture ?? RuntimeInformation.OSArchitecture.ToString())}");
        sb.AppendLine($"- **Uptime:** {OrNa(c?.UptimeText)}");
        sb.AppendLine();

        // 3. Basic Hardware Summary
        sb.AppendLine("## 3. Core Hardware Summary");
        sb.AppendLine($"- **Manufacturer / Model:** {OrNa(c?.ManufacturerModel)}");
        sb.AppendLine($"- **Device Type / Build:** {OrNa(c?.DeviceType)} / {OrNa(c?.HardwareBuildType)}");
        sb.AppendLine($"- **Motherboard / BIOS:** {OrNa(c?.Motherboard)} | {OrNa(c?.BiosSummary)}");
        sb.AppendLine($"- **CPU:** {OrNa(c?.CpuSummary)}");
        sb.AppendLine($"- **RAM:** {OrNa(c?.RamTotalSummary)} ({c?.RamModules.Count ?? 0} module(s))");
        sb.AppendLine($"- **GPU:** {OrNa(c?.GpuSummary)}");
        sb.AppendLine($"- **Storage:** {OrNa(c?.StorageSummary)} ({c?.PhysicalDisks.Count ?? 0} physical, {c?.LogicalDisks.Count ?? 0} volumes)");
        sb.AppendLine();

        // 4. Entra ID / Domain / Workgroup Status
        sb.AppendLine("## 4. Entra ID / Domain / Workgroup Status");
        sb.AppendLine($"- **Join Status:** {OrNa(c?.Security.JoinStatusText)}");
        sb.AppendLine($"- **Domain Joined:** `{c?.Security.IsDomainJoined ?? false}`");
        sb.AppendLine($"- **Entra ID Joined:** `{c?.Security.IsEntraIdJoined ?? false}`");
        sb.AppendLine($"- **Workplace Joined (Entra Registered):** `{c?.Security.IsWorkplaceJoined ?? false}`");
        sb.AppendLine();

        // 5. Application Runtime Privileges
        sb.AppendLine("## 5. Application Runtime Privileges");
        sb.AppendLine($"- **Elevated Administrator:** `{(req.IsAdministrator ? "Yes (Elevated)" : "No (Standard User)")}`");
        sb.AppendLine($"- **Developer Mode:** `{req.DeveloperModeEnabled}` | **Verbose Logging:** `{req.VerboseLoggingEnabled}`");
        sb.AppendLine();

        // 6. Succeeded vs Failed Inventory Collection
        sb.AppendLine("## 6. Inventory Collection Results");
        int wmiOk = safeWmi.Count(w => w.Succeeded);
        int wmiFail = safeWmi.Count(w => !w.Succeeded);
        int warnCount = report?.Warnings.Count ?? 0;
        sb.AppendLine($"- **WMI/CIM Queries:** `{wmiOk}` succeeded, `{wmiFail}` failed (total `{safeWmi.Count}`)");
        sb.AppendLine($"- **Collection Warnings:** `{warnCount}`");
        if (c is not null && c.FieldReliabilities.Count > 0)
        {
            sb.AppendLine("- **Field Reliability Breakdown:** " + string.Join(", ", c.FieldReliabilities.Select(kv => $"`{kv.Key}={kv.Value}`")));
        }
        sb.AppendLine();

        // 7. Detected Errors
        List<DiagnosticLogEvent> errors = safeEvents.Where(e => e.Level == "ERROR").ToList();
        List<DiagnosticLogEvent> warns = safeEvents.Where(e => e.Level == "WARN").ToList();
        sb.AppendLine("## 7. Detected Errors & Warnings");
        sb.AppendLine($"- **Application Errors:** `{errors.Count}` | **Application Warnings:** `{warns.Count}`");
        if (errors.Count == 0 && warnCount == 0)
        {
            sb.AppendLine("- No runtime errors or collection warnings detected.");
        }
        else
        {
            foreach (DiagnosticLogEvent err in errors.Take(15))
            {
                sb.AppendLine($"- `[ERROR]` `{err.Module}` ({OrNa(err.ErrorCode)}): {err.Message}");
            }
            if (report is not null)
            {
                foreach (CollectionWarning cw in report.Warnings.Take(15))
                {
                    sb.AppendLine($"- `[COLLECTION_WARN]` `{cw.Category}/{cw.FieldName}`: {cw.Reason}");
                }
            }
        }
        sb.AppendLine();

        // 8. Recurring Error Counts
        sb.AppendLine("## 8. Recurring Error & Warning Counts");
        var recurring = safeEvents
            .Where(e => e.Level is "ERROR" or "WARN")
            .GroupBy(e => $"{e.Level} | {e.Module} | {e.EventId} | {NormalizeRecurringMessage(e.Message)}", StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .Take(10)
            .ToList();
        if (recurring.Count == 0)
        {
            sb.AppendLine("- None.");
        }
        else
        {
            sb.AppendLine("| Count | Signature |");
            sb.AppendLine("|---:|---|");
            foreach (var g in recurring)
            {
                sb.AppendLine($"| {g.Count()} | `{g.Key.Replace("|", "/")}` |");
            }
        }
        sb.AppendLine();

        // 9. WMI / CIM Issues
        sb.AppendLine("## 9. WMI / CIM Query Diagnostics");
        List<DiagnosticWmiRecord> failedWmi = safeWmi.Where(w => !w.Succeeded).ToList();
        if (failedWmi.Count == 0)
        {
            sb.AppendLine($"- All `{safeWmi.Count}` WMI/CIM queries completed without error.");
        }
        else
        {
            sb.AppendLine("| Namespace | Field | Error Code | Message |");
            sb.AppendLine("|---|---|---|---|");
            foreach (DiagnosticWmiRecord fw in failedWmi.Take(20))
            {
                sb.AppendLine($"| `{fw.Namespace}` | `{fw.Category}/{fw.FieldName}` | `{OrNa(fw.ErrorCode)}` | {fw.ErrorMessage.Replace("|", "/")} |");
            }
        }
        sb.AppendLine();

        // 10. Network Detection Results
        sb.AppendLine("## 10. Network Adapter Detection Results");
        sb.AppendLine($"- **Total Adapters Detected:** `{netList.Count}` (`{netList.Count(a => a.IsUp)}` Connected, `{netList.Count(a => !a.IsVirtual && !a.IsVpn)}` Physical, `{netList.Count(a => a.IsVpn)}` VPN, `{netList.Count(a => a.IsVirtual && !a.IsVpn)}` Virtual)");
        foreach (NetworkAdapterInfo n in netList.Take(10))
        {
            string vlanTxt = string.IsNullOrWhiteSpace(n.VlanId) ? "N/A" : n.VlanId;
            sb.AppendLine($"- **{OrNa(n.Name)}** (`{n.AdapterCategory}/{OrNa(n.MediaKind)}`, `{OrNa(n.ConnectionStatus)}`): Speed={OrNa(n.LinkSpeed)}, DHCP={n.DhcpEnabled}, VLAN={vlanTxt}");
        }
        sb.AppendLine();

        // 11. Software Detection Results
        sb.AppendLine("## 11. Installed Software Detection Results");
        sb.AppendLine($"- **Total Applications:** `{swSummary.TotalCount}` (64-bit: `{swSummary.Count64Bit}`, 32-bit: `{swSummary.Count32Bit}`, Unknown Arch: `{swSummary.CountUnknownArch}`)");
        sb.AppendLine($"- **Scope Breakdown:** System=`{swSummary.SystemScopeCount}`, User=`{swSummary.UserScopeCount}`, Unique Publishers=`{swSummary.UniquePublisherCount}`");
        if (swSummary.CategoryCounts.Count > 0)
        {
            sb.AppendLine("- **Categories:** " + string.Join(", ", swSummary.CategoryCounts.Select(kv => $"{kv.Key} (`{kv.Value}`)")));
        }
        sb.AppendLine();

        // 12. Serial Number Verification Results
        sb.AppendLine("## 12. Device Serial Number Verification");
        SerialVerificationResult? sv = c?.SerialVerification;
        if (sv is null || sv.Sources.Count == 0)
        {
            sb.AppendLine("- Multi-source serial verification data not collected in this snapshot.");
        }
        else
        {
            sb.AppendLine($"- **Status:** `{sv.Status}` | **Primary Source:** `{OrNa(sv.PrimarySource)}` | **Resolved Value:** `{OrNa(sv.ResolvedSerial)}`");
            if (!string.IsNullOrWhiteSpace(sv.ConflictSummary))
            {
                sb.AppendLine($"- **Conflict Details:** `{sv.ConflictSummary}`");
            }
            sb.AppendLine();
            sb.AppendLine("| Source | Query OK | Placeholder | Value |");
            sb.AppendLine("|---|---|---|---|");
            foreach (SerialSourceReading src in sv.Sources)
            {
                string val = !string.IsNullOrWhiteSpace(src.CleanedValue) ? src.CleanedValue : (string.IsNullOrWhiteSpace(src.RawValue) ? "(empty)" : src.RawValue);
                sb.AppendLine($"| `{src.Source}` | `{src.QuerySucceeded}` | `{src.IsPlaceholder}` | `{val}` |");
            }
        }
        sb.AppendLine();

        // 13. Performance & Execution Metrics
        sb.AppendLine("## 13. Performance & Execution Metrics");
        sb.AppendLine($"- **Total WMI Query Time:** `{safeWmi.Sum(w => w.DurationMs)} ms` across `{safeWmi.Count}` queries");
        if (snap.Metrics.Count == 0)
        {
            sb.AppendLine("- No custom operation timing metrics recorded yet.");
        }
        else
        {
            foreach (DiagnosticMetricRecord m in snap.Metrics.TakeLast(15))
            {
                sb.AppendLine($"- `{m.Operation}`: `{m.DurationMs} ms` (Succeeded=`{m.Succeeded}`)");
            }
        }
        sb.AppendLine();

        // 14. Recommended Investigation / Development Areas
        sb.AppendLine("## 14. Recommended Investigation & Development Areas");
        var recs = new List<string>();
        if (!req.IsAdministrator)
            recs.Add("Re-test with Administrator elevation to verify TPM (`Win32_Tpm`), BitLocker (`Win32_EncryptableVolume`), SMART, and `C:\\Windows\\Minidump` full telemetry.");
        if (failedWmi.Count > 0)
            recs.Add($"Investigate `{failedWmi.Count}` failed WMI/CIM queries in `diagnostics/wmi/wmi_diagnostics.json` (check namespace availability, OEM driver exposure, or access permissions).");
        if (sv is { Status: SerialVerificationStatus.Conflicting or SerialVerificationStatus.InvalidPlaceholder or SerialVerificationStatus.Missing })
            recs.Add($"Inspect multi-source serial verification (`Status={sv.Status}`) for vendor-specific SMBIOS behavior on `{OrNa(c?.ManufacturerModel)}`.");
        if (swSummary.CountUnknownArch > 0)
            recs.Add($"Improve architecture inference for `{swSummary.CountUnknownArch}` per-user applications lacking explicit 32/64-bit markers.");
        if (errors.Count > 0)
            recs.Add($"Review `{errors.Count}` runtime error(s) in `diagnostics/errors/errors.txt` and `diagnostics/exceptions/exceptions.json`.");
        if (recs.Count == 0)
            recs.Add("No critical anomalies detected on this endpoint. Compare this bundle against additional Windows 10/11, Entra ID, and Domain test devices.");

        foreach (string r in recs)
        {
            sb.AppendLine($"- {r}");
        }

        return sb.ToString();
    }

    private static string NormalizeRecurringMessage(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return string.Empty;
        return message.Length > 100 ? message[..100] : message;
    }

    private static string OrNa(string? value) => string.IsNullOrWhiteSpace(value) ? "N/A" : value.Trim();
}
