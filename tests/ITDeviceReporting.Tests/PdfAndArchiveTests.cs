using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using ITDeviceReporting.Security;
using Xunit;

namespace ITDeviceReporting.Tests;

public sealed class PdfAndArchiveTests
{
    private static FullDeviceReport CreateSampleReport(ReportMode mode, string lang)
    {
        var loc = new JsonLocalizer(lang);
        var core = new CoreInventoryData
        {
            DeviceType = loc.Get("chassis.laptop"),
            ComputerName = "CORP-LT-07",
            ActiveUser = "CORP\\<script>alert(1)</script>mustafa",
            Manufacturer = "Lenovo",
            Model = "ThinkPad X1 Carbon Gen 12",
            SerialNumber = "PF4X9012",
            SystemUuid = "11223344-5566-7788-99AA-BBCCDDEEFF00",
            Motherboard = "LENOVO 21KCCTO1WW",
            BiosVersion = "N3YET68W (1.33)",
            BiosReleaseDate = "2026-02-10",
            CpuName = "Intel Core Ultra 7 165U",
            CpuCores = 12,
            CpuLogicalProcessors = 14,
            CpuSummary = "Intel Core Ultra 7 165U | 12C / 14T",
            TotalRamGb = 32,
            FreeRamGb = 19.4,
            RamTotalSummary = "32 GB LPDDR5X",
            RamModulesSummary = "32 GB LPDDR5X-6400 (Onboard)",
            GpuSummary = "Intel Graphics (4 GB)",
            MonitorsSummary = "Lenovo 14\" IPS (Dahili) + Dell U2723QE",
            ResolutionSummary = "1920x1200 @ 60 Hz | 3840x2160 @ 60 Hz",
            StorageSummary = "SK hynix PC801 1024 GB (NVMe SSD)",
            SystemDriveSummary = "512 GB boş / 953 GB (53.7%)",
            BatterySummary = "92% | Sağlık: %96",
            OsSummary = "Microsoft Windows 11 Pro 64-bit | 25H2 (26200.1234)",
            OsInstallDate = "2025-11-20",
            LastBootText = "2026-12-14 08:15",
            UptimeText = "0g 6s",
            NetworkAdapters =
            [
                new NetworkAdapterInfo
                {
                    Description = "Intel Wi-Fi 6E AX211 160MHz",
                    IpAddresses = "10.20.4.42",
                    MacAddress = "AA:BB:CC:DD:EE:11",
                    DefaultGateway = "10.20.4.1",
                    DnsServers = "10.20.0.10",
                    DhcpEnabled = true,
                    IsUp = true
                }
            ],
            Security = new SecuritySummary
            {
                JoinStatusText = "Microsoft Entra ID",
                SecureBootEnabled = true,
                SecureBootText = loc.Get("common.enabled"),
                TpmPresent = true,
                TpmReady = true,
                TpmText = "TPM 2.0 (Aktif)",
                BitLockerProtected = true,
                BitLockerText = loc.Get("common.bitlockerOn"),
                AntivirusActive = true,
                AntivirusText = "Windows Defender (Aktif)",
                LicenseStatusCode = 1,
                LicenseText = "Lisanslı"
            }
        };

        return new FullDeviceReport
        {
            Mode = mode,
            LanguageCode = lang,
            GeneratedAt = new DateTimeOffset(2026, 12, 14, 14, 30, 0, TimeSpan.FromHours(3)),
            ComputerName = core.ComputerName,
            IsAdministrator = false,
            Core = core
        };
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("en-US")]
    public void OnePageSummaryHtmlContainsLogoEncodesXssAndIsOffline(string lang)
    {
        var loc = new JsonLocalizer(lang);
        FullDeviceReport report = CreateSampleReport(ReportMode.OnePageSummary, lang);
        string tempDir = Path.Combine(Path.GetTempPath(), "ITR_OnePageHtml_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            string htmlPath = Path.Combine(tempDir, "onepage.html");
            new HtmlReportGenerator().Generate(report, loc, htmlPath);

            Assert.True(File.Exists(htmlPath));
            string html = File.ReadAllText(htmlPath);

            Assert.Contains("@page", html);
            Assert.Contains("size: A4 portrait", html);
            Assert.Contains("data:image/png;base64,", html);
            Assert.DoesNotContain("<script>alert(1)</script>", html);
            Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html);
            Assert.DoesNotContain("https://", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("http://", html, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Mustafa Gültekin", html);
            Assert.Contains("CORP-LT-07", html);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void PdfGeneratorOnePageSummaryProducesStrictlySingleA4Page()
    {
        if (PdfReportGenerator.FindBrowserExecutable() is null)
        {
            return; // Skip gracefully on headless build agents without Edge/Chrome
        }

        var loc = new JsonLocalizer("tr-TR");
        FullDeviceReport report = CreateSampleReport(ReportMode.OnePageSummary, "tr-TR");
        string tempDir = Path.Combine(Path.GetTempPath(), "ITR_OnePagePdf_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            string htmlPath = Path.Combine(tempDir, "onepage.html");
            string pdfPath = Path.Combine(tempDir, "onepage.pdf");
            report.Files.HtmlPath = htmlPath;

            new HtmlReportGenerator().Generate(report, loc, htmlPath);
            new PdfReportGenerator().Generate(report, loc, pdfPath);

            Assert.True(PdfReportGenerator.IsValidPdfFile(pdfPath));
            int pages = PdfReportGenerator.CountPdfPages(pdfPath);
            Assert.Equal(1, pages);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void PdfGeneratorStandardReportProducesValidPdf()
    {
        if (PdfReportGenerator.FindBrowserExecutable() is null)
        {
            return;
        }

        var loc = new JsonLocalizer("tr-TR");
        FullDeviceReport report = CreateSampleReport(ReportMode.Standard, "tr-TR");
        string tempDir = Path.Combine(Path.GetTempPath(), "ITR_StdPdf_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            string htmlPath = Path.Combine(tempDir, "standard.html");
            string pdfPath = Path.Combine(tempDir, "standard.pdf");
            report.Files.HtmlPath = htmlPath;

            new HtmlReportGenerator().Generate(report, loc, htmlPath);
            new PdfReportGenerator().Generate(report, loc, pdfPath);

            Assert.True(PdfReportGenerator.IsValidPdfFile(pdfPath));
            Assert.True(PdfReportGenerator.CountPdfPages(pdfPath) >= 1);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void ReportArchiveServicePersistsRenamesExportsDeletesAndProtectsOutsideFiles()
    {
        string archiveRoot = Path.Combine(Path.GetTempPath(), "ITR_Archive_" + Guid.NewGuid().ToString("N"));
        string exportDir = Path.Combine(Path.GetTempPath(), "ITR_Export_" + Guid.NewGuid().ToString("N"));
        string outsideFile = Path.Combine(Path.GetTempPath(), "ITR_Outside_" + Guid.NewGuid().ToString("N") + ".txt");

        try
        {
            ReportArchiveService.EnsureStructure(archiveRoot);
            Assert.True(Directory.Exists(ReportArchiveService.GetPdfDirectory(archiveRoot)));
            Assert.True(Directory.Exists(ReportArchiveService.GetHtmlDirectory(archiveRoot)));
            Assert.True(Directory.Exists(ReportArchiveService.GetArchiveDirectory(archiveRoot)));

            string pdfFile = Path.Combine(ReportArchiveService.GetPdfDirectory(archiveRoot), "test_report.pdf");
            string htmlFile = Path.Combine(ReportArchiveService.GetHtmlDirectory(archiveRoot), "test_report.html");
            string csvFile = Path.Combine(ReportArchiveService.GetArchiveDirectory(archiveRoot), "test_report.csv");
            File.WriteAllText(pdfFile, "%PDF-1.4\n" + new string('A', 200));
            File.WriteAllText(htmlFile, "<html><body>OK</body></html>");
            File.WriteAllText(csvFile, "A,B\n1,2");
            File.WriteAllText(outsideFile, "MUST NOT BE DELETED");

            var report = CreateSampleReport(ReportMode.OnePageSummary, "tr-TR");
            report.Files.ReportId = "rpt001";
            report.Files.BaseFileName = "test_report";
            report.Files.PdfPath = pdfFile;
            report.Files.HtmlPath = htmlFile;
            report.Files.CsvPath = csvFile;

            var svc1 = new ReportArchiveService();
            ReportArchiveEntry registered = svc1.RegisterReport(archiveRoot, report);
            Assert.Equal(ReportArchiveStatus.Available, registered.ResolveStatus());

            // Simulate application restart with a fresh service instance
            var svc2 = new ReportArchiveService();
            ReportArchiveIndex reloaded = svc2.LoadIndex(archiveRoot);
            Assert.Single(reloaded.Reports);
            Assert.Equal("rpt001", reloaded.Reports[0].Id);

            // Rename with unsafe path traversal characters -> must sanitize safely
            ReportArchiveEntry? renamed = svc2.RenameReport(archiveRoot, "rpt001", "..\\..\\Quarterly:Audit*2026");
            Assert.NotNull(renamed);
            Assert.DoesNotContain("..", renamed!.DisplayName);
            Assert.DoesNotContain("\\", renamed.DisplayName);
            Assert.True(File.Exists(renamed.PdfPath));
            Assert.True(File.Exists(renamed.HtmlPath));
            Assert.True(File.Exists(renamed.CsvPath));
            Assert.False(File.Exists(pdfFile));

            // Export copies all 3 files
            Directory.CreateDirectory(exportDir);
            int exported = svc2.ExportReport(renamed, exportDir);
            Assert.Equal(3, exported);

            // Delete 1 file externally -> Partial status; delete all -> Missing status
            File.Delete(renamed.CsvPath);
            Assert.Equal(ReportArchiveStatus.Partial, renamed.ResolveStatus());
            File.Delete(renamed.PdfPath);
            File.Delete(renamed.HtmlPath);
            Assert.Equal(ReportArchiveStatus.Missing, renamed.ResolveStatus());

            // Security check: entry pointing outside archive root must never delete outside file
            var outsideReport = CreateSampleReport(ReportMode.Standard, "en-US");
            outsideReport.Files.ReportId = "rpt_out";
            outsideReport.Files.BaseFileName = "outside";
            outsideReport.Files.HtmlPath = outsideFile;
            svc2.RegisterReport(archiveRoot, outsideReport);

            Assert.True(svc2.DeleteReport(archiveRoot, "rpt_out"));
            Assert.True(File.Exists(outsideFile)); // Outside file MUST stay intact!

            // Delete primary report and confirm index is empty
            Assert.True(svc2.DeleteReport(archiveRoot, "rpt001"));
            Assert.Empty(svc2.LoadIndex(archiveRoot).Reports);
        }
        finally
        {
            if (Directory.Exists(archiveRoot)) Directory.Delete(archiveRoot, recursive: true);
            if (Directory.Exists(exportDir)) Directory.Delete(exportDir, recursive: true);
            if (File.Exists(outsideFile)) File.Delete(outsideFile);
        }
    }

    [Fact]
    public void CommandLineGuardAcceptsOnePageSummaryMode()
    {
        LaunchArguments args = CommandLineGuard.Parse(["--lang", "tr-TR", "--mode", "OnePageSummary", "--autorun"]);
        Assert.Equal("tr-TR", args.LanguageCode);
        Assert.Equal("OnePageSummary", args.Mode);
        Assert.True(args.AutoRun);

        LaunchArguments bad = CommandLineGuard.Parse(["--mode", "Injected;cmd"]);
        Assert.Null(bad.Mode);
    }
}
