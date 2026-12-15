using System.IO.Compression;
using System.Text;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using ITDeviceReporting.Security;
using Xunit;

namespace ITDeviceReporting.Tests;

public sealed class AuditHardeningV093Tests
{
    [Fact]
    public void MaskedReportLeaksZeroPiiAcrossAllFiveExportFormats()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "SysLedger_MaskLeak_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var loc = new JsonLocalizer("tr-TR");
            const string rawUser = @"CORP\jane.synthetic";
            const string rawSerial = "SN99887766XYZ";
            const string rawRamSerial = "RAMSERIAL7766";
            const string rawDiskSerial = "DISKSR554433";
            const string rawIpv4 = "10.24.55.99";
            const string rawIpv6 = "2001:db8:abcd::42";
            const string rawMac = "AA:BB:CC:DD:EE:FF";
            const string rawUsbTail = "REALUSBSERIAL999";
            const string rawProfile = @"C:\Users\jane.synthetic\Documents\Secret";

            var report = new FullDeviceReport
            {
                Mode = ReportMode.Advanced,
                LanguageCode = "tr-TR",
                ComputerName = "CORP-LT-07",
                TargetUser = rawUser,
                Core = new CoreInventoryData
                {
                    ComputerName = "CORP-LT-07",
                    ActiveUser = rawUser,
                    Manufacturer = "Contoso",
                    Model = "Workstation X1",
                    SerialNumber = rawSerial,
                    SystemUuid = "12345678-90AB-CDEF-1234-567890ABCDEF",
                    NetworkSummary = $"Intel Wi-Fi [IP: {rawIpv4}, {rawIpv6} | MAC: {rawMac}]",
                    RamModules = [new RamModuleInfo { Slot = "DIMM1", CapacityGb = 16, SerialNumber = rawRamSerial }],
                    PhysicalDisks =
                    [
                        new PhysicalDiskInfo { Model = "Contoso NVMe 1TB", SizeGb = 953, SerialNumber = rawDiskSerial, HealthStatus = "Healthy" },
                        new PhysicalDiskInfo { Model = "Contoso NVMe 1TB", SizeGb = 953, SerialNumber = "Cihaz tarafından sağlanmadı", HealthStatus = "Healthy" }
                    ],
                    NetworkAdapters =
                    [
                        new NetworkAdapterInfo
                        {
                            Description = "Intel Wi-Fi",
                            MacAddress = rawMac,
                            IpAddresses = $"{rawIpv4}, {rawIpv6}",
                            DefaultGateway = "10.24.55.1",
                            DnsServers = "10.24.55.53",
                            IsUp = true
                        }
                    ],
                    StandardFields =
                    [
                        new(loc.Get("field.activeUser"), rawUser),
                        new(loc.Get("field.serialNumber"), rawSerial),
                        new(loc.Get("field.networkAdapters"), $"IP: {rawIpv4}, {rawIpv6} | MAC: {rawMac}")
                    ],
                    FieldGroups =
                    [
                        new(loc.Get("group.device"), [loc.Get("field.activeUser"), loc.Get("field.serialNumber")]),
                        new(loc.Get("group.network"), [loc.Get("field.networkAdapters")])
                    ]
                },
                Peripherals = new PeripheralInventoryData
                {
                    Mice =
                    [
                        new PeripheralDevice
                        {
                            Category = "Mouse",
                            Manufacturer = "Logitech",
                            Model = "MX Master",
                            SerialNumber = "MOUSE998877",
                            DeviceId = $@"USB\VID_046D&PID_C539\{rawUsbTail}",
                            ContainerId = "11112222-3333-4444-5555-666677778888"
                        }
                    ]
                },
                Telemetry = new HealthTelemetryData
                {
                    NetworkProbeExecuted = true,
                    TestedGateway = "10.24.55.1",
                    GatewayPingSuccess = false,
                    TestedDnsServer = "10.24.55.53",
                    DnsTcp53Success = false
                },
                Warnings =
                [
                    new CollectionWarning { Category = "Test", FieldName = "Path", Reason = $"Blocked reading {rawProfile} at {rawIpv4}" }
                ],
                Files = new ReportOutputFiles
                {
                    ReportId = "abc123def456",
                    BaseFileName = "CORP-LT-07_Test",
                    OutputDirectory = rawProfile,
                    HtmlPath = Path.Combine(rawProfile, "test.html"),
                    PdfPath = Path.Combine(rawProfile, "test.pdf")
                }
            };

            SensitiveDataMasker.Apply(report);
            report.Health = new HealthEvaluator().Evaluate(report.Core, report.Telemetry, true, loc);
            SensitiveDataMasker.MaskPostEvaluation(report);

            string htmlPath = Path.Combine(tempDir, "masked.html");
            string pdfPath = Path.Combine(tempDir, "masked.pdf");
            string csvPath = Path.Combine(tempDir, "masked.csv");
            string jsonPath = Path.Combine(tempDir, "masked.json");
            string docxPath = Path.Combine(tempDir, "masked.docx");

            var htmlGen = new HtmlReportGenerator();
            htmlGen.Generate(report, loc, htmlPath);
            new PdfReportGenerator(htmlGen).Generate(report, loc, pdfPath);
            new CsvReportGenerator().Generate(report, loc, csvPath);
            new JsonReportGenerator().Generate(report, loc, jsonPath);
            new DocxReportGenerator().Generate(report, loc, docxPath);

            string html = File.ReadAllText(htmlPath, Encoding.UTF8);
            string csv = File.ReadAllText(csvPath, Encoding.UTF8);
            string json = File.ReadAllText(jsonPath, Encoding.UTF8);
            string docxXml;
            using (ZipArchive zip = ZipFile.OpenRead(docxPath))
            {
                using var sr = new StreamReader(zip.GetEntry("word/document.xml")!.Open(), Encoding.UTF8);
                docxXml = sr.ReadToEnd();
            }

            string[] secrets = [rawUser, rawSerial, rawRamSerial, rawDiskSerial, rawIpv4, rawIpv6, rawMac, rawUsbTail, "10.24.55.1", "10.24.55.53", "jane.synthetic"];
            foreach (string secret in secrets)
            {
                Assert.DoesNotContain(secret, html, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(secret, csv, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(secret, json, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(secret, docxXml, StringComparison.OrdinalIgnoreCase);
            }

            // Placeholder multi-word disk serial must NOT be mangled into "Ci********dı"
            Assert.Equal("Cihaz tarafından sağlanmadı", report.Core.PhysicalDisks[1].SerialNumber);

            // Live report.Files remains intact for ReportArchiveService / UI while JSON omits local user path
            Assert.Equal(rawProfile, report.Files.OutputDirectory);
            FullDeviceReport? reloaded = ReportDiffService.TryLoadJsonReport(jsonPath);
            Assert.NotNull(reloaded);
            Assert.True(reloaded!.IsMasked);
            Assert.Equal(string.Empty, reloaded.Files.OutputDirectory);
            Assert.True(PdfReportGenerator.CountPdfPages(pdfPath) >= 1);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void ArchiveServiceSanitizesTamperedIndexPathsAndBlocksOutOfRootExport()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "SysLedger_ArchSec_" + Guid.NewGuid().ToString("N"));
        string exportDir = Path.Combine(Path.GetTempPath(), "SysLedger_ArchExp_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        Directory.CreateDirectory(exportDir);
        try
        {
            ReportArchiveService.EnsureStructure(tempRoot);
            string validHtml = Path.Combine(ReportArchiveService.GetHtmlDirectory(tempRoot), "valid.html");
            File.WriteAllText(validHtml, "<html></html>");

            string tamperedJson = $$"""
            {
              "Reports": [
                {
                  "Id": "tampered1",
                  "DisplayName": "Tampered",
                  "HtmlPath": "C:\\Windows\\System32\\cmd.exe",
                  "PdfPath": "{{validHtml.Replace("\\", "\\\\")}}",
                  "JsonPath": "C:\\Windows\\win.ini",
                  "OutputDirectory": "\\\\attacker\\share"
                },
                {
                  "Id": "legit1",
                  "DisplayName": "Legit",
                  "HtmlPath": "{{validHtml.Replace("\\", "\\\\")}}",
                  "OutputDirectory": "{{tempRoot.Replace("\\", "\\\\")}}"
                }
              ]
            }
            """;
            File.WriteAllText(ReportArchiveService.GetIndexPath(tempRoot), tamperedJson, Encoding.UTF8);

            var svc = new ReportArchiveService();
            ReportArchiveIndex idx = svc.LoadIndex(tempRoot);

            ReportArchiveEntry tampered = Assert.Single(idx.Reports, r => r.Id == "tampered1");
            Assert.Equal(string.Empty, tampered.HtmlPath);
            Assert.Equal(string.Empty, tampered.PdfPath); // wrong extension (.html in PdfPath)
            Assert.Equal(string.Empty, tampered.JsonPath);
            Assert.Equal(Path.GetFullPath(tempRoot), tampered.OutputDirectory);

            ReportArchiveEntry legit = Assert.Single(idx.Reports, r => r.Id == "legit1");
            Assert.Equal(validHtml, legit.HtmlPath);
            Assert.Equal(1, svc.ExportReport(legit, exportDir));
            Assert.Equal(0, svc.ExportReport(tampered, exportDir));
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            if (Directory.Exists(exportDir)) Directory.Delete(exportDir, true);
        }
    }

    [Fact]
    public void SafeProcessRunnerEscapesTrailingBackslashAndRejectsUntrustedPaths()
    {
        Assert.Equal("\"C:\\IT Reports\\\\\"", SafeProcessRunner.EscapeWindowsArgument(@"C:\IT Reports\"));
        Assert.Equal("\"C:\\My \\\"Quoted\\\" Dir\\\\\"", SafeProcessRunner.EscapeWindowsArgument(@"C:\My ""Quoted"" Dir\"));
        Assert.Equal("--autorun", SafeProcessRunner.EscapeWindowsArgument("--autorun"));

        string fakeExe = Path.Combine(Path.GetTempPath(), $"untrusted_{Guid.NewGuid():N}.exe");
        ProcessRunResult run = SafeProcessRunner.TryRunProtectedExecutable(fakeExe, ["/c", "echo hi"], 500);
        Assert.False(run.Succeeded);
    }

    [Fact]
    public void CommandLineGuardSupportsNegativeAndNetProbeFlags()
    {
        LaunchArguments parsed = CommandLineGuard.Parse(["--no-software", "--no-mask", "--net-probe", "--silent"]);
        Assert.False(parsed.IncludeInstalledSoftware);
        Assert.Equal(false, parsed.IncludeInstalledSoftwareOverride);
        Assert.False(parsed.MaskSensitiveData);
        Assert.Equal(false, parsed.MaskSensitiveDataOverride);
        Assert.Equal(true, parsed.EnableNetworkProbe);
        Assert.True(parsed.Silent);

        IReadOnlyList<string> rebuilt = CommandLineGuard.BuildSafeArgumentList(
            "tr-TR", "Advanced", @"C:\IT Reports\", autoRun: true,
            includeInstalledSoftware: false, includeDocx: false, maskSensitiveData: false, enableNetworkProbe: false);
        Assert.Contains("--no-software", rebuilt);
        Assert.Contains("--no-mask", rebuilt);
        Assert.Contains("--no-net-probe", rebuilt);
        int outIdx = rebuilt.ToList().IndexOf("--out");
        Assert.False(rebuilt[outIdx + 1].EndsWith('\\'));
    }

    [Fact]
    public void PathSecurityDistinguishesNormalDirectoriesAndValidatesReportExtensions()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "SysLedger_PathCheck_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        try
        {
            string pdf = Path.Combine(tempRoot, "sample.pdf");
            string exe = Path.Combine(tempRoot, "evil.exe");
            File.WriteAllText(pdf, "%PDF-1.4\n");
            File.WriteAllText(exe, "MZ");

            Assert.False(PathSecurity.IsSymlinkOrJunction(tempRoot));
            Assert.False(PathSecurity.IsSymlinkOrJunction(pdf));
            Assert.True(PathSecurity.IsAllowedReportFilePath(tempRoot, pdf, ".pdf"));
            Assert.False(PathSecurity.IsAllowedReportFilePath(tempRoot, exe, ".pdf", ".html"));
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
        }
    }

    [Fact]
    public void EmptyTelemetryDoesNotProduce100ExcellentScoreInAnyReport()
    {
        var loc = new JsonLocalizer("tr-TR");
        HealthAnalysisResult health = new HealthEvaluator().Evaluate(new CoreInventoryData(), new HealthTelemetryData(), false, loc);

        Assert.False(health.HasMeasuredScore);
        Assert.Equal(0, health.OverallScore);
        Assert.Equal("insufficient", health.StatusCategoryKey);
        Assert.Equal("insufficient", health.ScoreBandKey);

        var report = new FullDeviceReport
        {
            Mode = ReportMode.Advanced,
            LanguageCode = "tr-TR",
            ComputerName = "EMPTY-PC",
            Core = new CoreInventoryData { ComputerName = "EMPTY-PC" },
            Telemetry = new HealthTelemetryData(),
            Health = health
        };

        string html = new HtmlReportGenerator().BuildHtml(report, loc);
        string csv = new CsvReportGenerator().BuildCsv(report, loc);

        Assert.DoesNotContain("100 / 100", html);
        Assert.DoesNotContain("Mükemmel", html);
        Assert.DoesNotContain("100 (Mükemmel)", csv);
        Assert.Contains(health.StatusCategoryLabel, csv);
    }

    [Fact]
    public void HtmlReportUsesStrictScriptHashCspCellIndexSortingAndSafeXmlEscape()
    {
        var loc = new JsonLocalizer("tr-TR");
        var report = new FullDeviceReport
        {
            Mode = ReportMode.Advanced,
            LanguageCode = "tr-TR",
            ComputerName = "CORP-LT-07",
            Core = new CoreInventoryData
            {
                ComputerName = "CORP-LT-07",
                PhysicalDisks =
                [
                    new PhysicalDiskInfo { Model = "DualNVMe 1TB", SizeGb = 953, HealthStatus = "Healthy" },
                    new PhysicalDiskInfo { Model = "DualNVMe 1TB", SizeGb = 953, HealthStatus = "Unhealthy" }
                ]
            },
            Telemetry = new HealthTelemetryData
            {
                DiskHealth =
                [
                    new DiskHealthTelemetry { Model = "DualNVMe 1TB", SmartStatusText = "SMART Sağlıklı", SmartReliability = DataReliability.Verified },
                    new DiskHealthTelemetry { Model = "DualNVMe 1TB", SmartStatusText = "SMART Arıza Uyarısı", SmartReliability = DataReliability.Verified }
                ]
            }
        };

        string html = new HtmlReportGenerator().BuildHtml(report, loc);
        Assert.DoesNotContain("script-src 'unsafe-inline'", html);
        Assert.Contains("script-src 'sha256-", html);
        Assert.DoesNotContain("onclick=\"window.print()\"", html);
        Assert.Contains("th.cellIndex", html);
        // Second identical-model disk must display its own fault instead of copying disk[0]
        Assert.Contains("SMART Arıza Uyarısı", html);

        // XML 1.0 forbidden U+FFFE / U+FFFF characters stripped
        string xmlSafe = SafeTextEncoder.XmlEscape("Hello\uFFFEWorld\uFFFF!");
        Assert.Equal("HelloWorld!", xmlSafe);
        Assert.Equal("A\\\\B\\\"C", SafeTextEncoder.CssStringEscape("A\\B\"C"));
    }
}
