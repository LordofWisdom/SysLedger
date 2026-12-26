using System.Collections;
using System.Reflection;
using System.Text.Json;
using ITDeviceReporting.Core.Interfaces;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>
/// Puts a synthetic secret into every text field of a report. A field that still shows it after masking must be listed
/// here as technical data, so a field added later cannot be forgotten: this test fails until someone decides about it.
/// </summary>
public sealed class MaskingFieldInventoryTests
{
    private const string Secret = @"\\CANARYSRV\CanaryShare C:\Users\canary.person\x canary.person@example.com 10.50.4.42";

    /// <summary>Hardware, Windows and fixed program texts, which stay readable on purpose (PRIVACY.md, section 3).</summary>
    private static readonly HashSet<string> TechnicalFields = new(StringComparer.Ordinal)
    {
        "Core.Battery.Name", "Core.Battery.Status",
        "Core.BatterySummary", "Core.BiosManufacturer", "Core.BiosReleaseDate", "Core.BiosSummary", "Core.BiosVersion",
        "Core.CpuName", "Core.CpuSummary", "Core.DeviceType", "Core.GpuSummary",
        "Core.Gpus.DriverDate", "Core.Gpus.DriverVersion", "Core.Gpus.Name", "Core.Gpus.Status", "Core.Gpus.WddmDriverVersion",
        "Core.HardwareBuildType",
        "Core.InstalledSoftware.Architecture", "Core.InstalledSoftware.Category", "Core.InstalledSoftware.InstallDate",
        "Core.InstalledSoftware.InstallSource", "Core.InstalledSoftware.InstallerType", "Core.InstalledSoftware.Scope",
        "Core.InstalledSoftware.Version",
        "Core.LastBootText",
        "Core.LogicalDisks.DriveLetter", "Core.LogicalDisks.FileSystem",
        "Core.Manufacturer", "Core.ManufacturerModel", "Core.Model", "Core.MonitorsSummary", "Core.Motherboard",
        "Core.NetworkAdapters.AdapterCategory", "Core.NetworkAdapters.ConnectionStatus", "Core.NetworkAdapters.DriverVersion",
        "Core.NetworkAdapters.LinkSpeed", "Core.NetworkAdapters.MediaKind", "Core.NetworkAdapters.SubnetMasks",
        "Core.NetworkAdapters.VlanId",
        "Core.OsArchitecture", "Core.OsBuildNumber", "Core.OsCaption", "Core.OsDisplayVersion", "Core.OsInstallDate",
        "Core.OsSummary", "Core.OsVersion",
        "Core.PhysicalDisks.BusType", "Core.PhysicalDisks.FirmwareVersion", "Core.PhysicalDisks.HealthStatus",
        "Core.PhysicalDisks.Manufacturer", "Core.PhysicalDisks.MediaType", "Core.PhysicalDisks.Model",
        "Core.PhysicalDisks.OperationalStatus",
        "Core.RamModules.Manufacturer", "Core.RamModules.MemoryType", "Core.RamModules.PartNumber", "Core.RamModules.Slot",
        "Core.RamModulesSummary", "Core.RamTotalSummary", "Core.ResolutionSummary",
        "Core.Security.AntivirusText", "Core.Security.BitLockerText", "Core.Security.FirmwareType",
        "Core.Security.LicenseName", "Core.Security.LicenseText", "Core.Security.SecureBootText",
        "Core.Security.TpmSpecVersion", "Core.Security.TpmText",
        "Core.SerialVerification.PrimarySource", "Core.SerialVerification.Sources.Source",
        "Core.StorageSummary", "Core.SystemDriveSummary", "Core.SystemSku", "Core.UptimeText", "Core.VirtualizationPlatform",
        "Handover.PhysicalCondition",
        "Health.Categories.DisplayName", "Health.Categories.Key", "Health.Categories.Summary",
        "Health.DataCoverageSummary",
        "Health.Findings.AdvancedInvestigation", "Health.Findings.CauseAndRisk", "Health.Findings.Component",
        "Health.Findings.ExpectedValue", "Health.Findings.Id", "Health.Findings.Recommendation",
        "Health.Findings.StandardReference", "Health.Findings.Title",
        "Health.ScoreBandKey", "Health.ScoreBandLabel", "Health.StatusCategoryKey", "Health.StatusCategoryLabel",
        "AppVersion", "LanguageCode",
        "Peripherals.Devices.Category", "Peripherals.Devices.Manufacturer", "Peripherals.Devices.Status",
        "Peripherals.Monitors.ConnectionType", "Peripherals.Monitors.Manufacturer", "Peripherals.Monitors.Model",
        "Peripherals.Monitors.ProductCode", "Peripherals.Monitors.RefreshRateHz", "Peripherals.Monitors.Resolution",
        "Peripherals.Monitors.ScreenSizeInches",
        "Telemetry.CrashDumps.DumpFiles.AnalysisNote", "Telemetry.CrashDumps.DumpFiles.FileName",
        "Telemetry.CrashDumps.DumpFiles.Kind", "Telemetry.CrashDumps.Note",
        "Telemetry.CriticalServices.DisplayName", "Telemetry.CriticalServices.ServiceName",
        "Telemetry.CriticalServices.StartMode", "Telemetry.CriticalServices.Status",
        "Telemetry.DefenderStatusText",
        "Telemetry.DiskHealth.HealthStatus", "Telemetry.DiskHealth.Model", "Telemetry.DiskHealth.SmartStatusText",
        "Telemetry.FirewallSummaryText", "Telemetry.LastHotFixId",
        "Telemetry.PendingRebootInfo.Reasons",
        "Telemetry.PendingRebootReasons",
        "Telemetry.RecentImportantEvents.Category", "Telemetry.RecentImportantEvents.Level",
        "Telemetry.WindowsUpdateStatus.LastSuccessfulUpdateTitle", "Telemetry.WindowsUpdateStatus.PendingUpdateTitles",
        "Telemetry.WindowsUpdateStatus.RecentInstalledUpdates.Description",
        "Telemetry.WindowsUpdateStatus.RecentInstalledUpdates.HotFixId",
        "Telemetry.WindowsUpdateStatus.RecentInstalledUpdates.InstalledOn", "Telemetry.WindowsUpdateStatus.SummaryText",
        "Telemetry.WindowsUpdateSummaryText",
        "Warnings.Category", "Warnings.FieldName",
        // Hold addresses only; the addresses in them are masked, other text cannot get there.
        "Core.NetworkAdapters.DefaultGateway", "Core.NetworkAdapters.DnsServers", "Core.NetworkAdapters.IpAddresses",
        "Core.NetworkAdapters.Ipv4Addresses", "Core.NetworkAdapters.Ipv6Addresses", "Telemetry.TestedDnsServer",
        "Telemetry.TestedGateway",
        // The program needs the real paths while it runs; the JSON report and the diagnostic package leave them out.
        "Files.BaseFileName", "Files.CsvPath", "Files.DocxPath", "Files.HtmlPath", "Files.JsonPath", "Files.OutputDirectory",
        "Files.PdfPath", "Files.PdfSkippedReason", "Files.ReportId",
    };

    [Fact]
    public void EveryTextFieldIsMaskedOrListedAsTechnical()
    {
        var report = new FullDeviceReport();
        Fill(report);
        SensitiveDataMasker.Apply(report, new byte[32]);

        var readable = new SortedSet<string>(StringComparer.Ordinal);
        Walk(report, string.Empty, readable);

        Assert.Empty(readable.Except(TechnicalFields));
        // A field that is masked by now has no place in the list any more.
        Assert.Empty(TechnicalFields.Except(readable));
    }

    [Fact]
    public void NamesOfThisOrganizationAreHiddenInProgramServiceAndEventNames()
    {
        FullDeviceReport report = HandoverTestKit.CreateReport();
        report.Handover!.OrganizationName = "Example Holding";
        report.Core.InstalledSoftware.Add(new InstalledSoftwareInfo
        {
            Name = "Example Holding Remote Access 4.2.0.1", Publisher = "Example Holding", Version = "4.2.0.1",
        });
        report.Core.InstalledSoftware.Add(new InstalledSoftwareInfo { Name = "Demo Editor 8.0.4.0", Publisher = "Demo Software Inc." });
        report.Telemetry = new HealthTelemetryData
        {
            ServiceCrashTopServices = ["Example Holding Agent (x3)"],
            RecentImportantEvents = [new SystemEventRecord { Source = "Example Holding Agent" }],
        };

        SensitiveDataMasker.Apply(report, new byte[32]);

        Assert.DoesNotContain("Example Holding", JsonSerializer.Serialize(report), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("*** Remote Access 4.2.0.1", report.Core.InstalledSoftware[^2].Name);
        Assert.Equal("Demo Editor 8.0.4.0", report.Core.InstalledSoftware[^1].Name);
        Assert.Equal("*** Agent (x3)", report.Telemetry.ServiceCrashTopServices[0]);
    }

    [Fact]
    public void JobTitlesAreHidden()
    {
        FullDeviceReport report = HandoverTestKit.CreateReport();
        report.Handover!.RecipientTitle = "Managing Director";
        report.Handover.TechnicianTitle = "Head of Demo Department";
        SensitiveDataMasker.Apply(report, new byte[32]);
        Assert.Equal(SensitiveDataMasker.MaskedToken, report.Handover.RecipientTitle);
        Assert.Equal(SensitiveDataMasker.MaskedToken, report.Handover.TechnicianTitle);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ErrorWhileCreatingThePdfIsMaskedLikeTheReport(bool mask)
    {
        string outDir = Path.Combine(Path.GetTempPath(), "ITR_PdfError_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outDir);
        try
        {
            var orchestrator = new ReportOrchestrator(
                new Collectors(), new Collectors(), new Collectors(), new HealthEvaluator(), new HtmlReportGenerator(),
                new DocxReportGenerator(), new CsvReportGenerator(), new FailingPdf(), new JsonReportGenerator());
            FullDeviceReport report = await orchestrator.RunAsync(
                new ReportOptions
                {
                    LanguageCode = "en-US", Mode = ReportMode.Advanced, OutputDirectory = outDir, ComputerName = "CORP-LT-07",
                    TargetUser = @"CORP\demo.user", MaskSensitiveData = mask, MaskAliasKey = new byte[32],
                },
                new JsonLocalizer("en-US"));

            string[] secrets = ["demo.user", "CORP-LT-07", "PF4X9012-DEMO"];
            string all = JsonSerializer.Serialize(report.Warnings) + report.Files.PdfSkippedReason +
                await File.ReadAllTextAsync(report.Files.JsonPath);
            Assert.Contains("is denied", all, StringComparison.Ordinal);
            foreach (string secret in secrets)
            {
                if (mask) Assert.DoesNotContain(secret, all, StringComparison.OrdinalIgnoreCase);
                else Assert.Contains(secret, all, StringComparison.OrdinalIgnoreCase);
            }
        }
        finally
        {
            Directory.Delete(outDir, recursive: true);
        }
    }

    private sealed class FailingPdf : IReportGenerator
    {
        public string Extension => ".pdf";

        public string Generate(FullDeviceReport report, ILocalizer localizer, string outputFilePath) =>
            throw new UnauthorizedAccessException(@"Access to the path 'C:\Users\demo.user\CORP-LT-07_PF4X9012-DEMO.pdf' is denied.");
    }

    private sealed class Collectors : ICoreInventoryCollector, IPeripheralCollector, IHealthTelemetryCollector
    {
        public Task<CoreInventoryData> CollectAsync(ReportOptions options, ILocalizer loc, IList<CollectionWarning> warnings, CancellationToken ct) =>
            Task.FromResult(new CoreInventoryData { ComputerName = "CORP-LT-07", ActiveUser = @"CORP\demo.user", SerialNumber = "PF4X9012-DEMO" });

        Task<PeripheralInventoryData> IPeripheralCollector.CollectAsync(ReportOptions options, ILocalizer loc, IList<CollectionWarning> warnings, CancellationToken ct) =>
            Task.FromResult(new PeripheralInventoryData());

        public Task<HealthTelemetryData> CollectAsync(CoreInventoryData core, ReportOptions options, ILocalizer loc, IList<CollectionWarning> warnings, CancellationToken ct) =>
            Task.FromResult(new HealthTelemetryData());
    }

    private static bool IsModel(Type type) => type.IsClass && type.Namespace == typeof(FullDeviceReport).Namespace;

    private static void Fill(object target)
    {
        foreach (PropertyInfo p in target.GetType().GetProperties().Where(p => p.CanWrite))
        {
            Type t = p.PropertyType;
            if (t == typeof(string)) p.SetValue(target, Secret);
            else if (t == typeof(List<string>)) p.SetValue(target, new List<string> { Secret });
            else if (t == typeof(List<KeyValuePair<string, string>>)) p.SetValue(target, new List<KeyValuePair<string, string>> { new("field", Secret) });
            else if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>) && IsModel(t.GetGenericArguments()[0]))
            {
                var list = (IList)Activator.CreateInstance(t)!;
                list.Add(Filled(t.GetGenericArguments()[0]));
                p.SetValue(target, list);
            }
            else if (IsModel(t)) p.SetValue(target, Filled(t));
        }
    }

    private static object Filled(Type type)
    {
        object item = Activator.CreateInstance(type)!;
        Fill(item);
        return item;
    }

    private static void Walk(object? value, string path, SortedSet<string> readable)
    {
        switch (value)
        {
            case null or IDictionary:
                return;
            case string s:
                if (s.Contains("canary", StringComparison.OrdinalIgnoreCase) || s.Contains("50.4", StringComparison.Ordinal)) readable.Add(path);
                return;
            case IEnumerable items:
                foreach (object? item in items) Walk(item is KeyValuePair<string, string> kv ? kv.Value : item, path, readable);
                return;
        }

        if (!IsModel(value.GetType())) return;
        foreach (PropertyInfo p in value.GetType().GetProperties())
        {
            // The five peripheral lists hold the same type and are masked by the same loop.
            string name = p.PropertyType == typeof(List<PeripheralDevice>) ? "Devices" : p.Name;
            Walk(p.GetValue(value), path.Length == 0 ? name : path + "." + name, readable);
        }
    }
}
