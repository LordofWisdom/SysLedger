using System.Text.Json;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>
/// SL-040: handover organization and department stay visible by default and are masked when masking is on.
/// All values are synthetic.
/// </summary>
public sealed class Sprint03HandoverMaskingTests
{
    private const string Organization = "Example Holding Ltd";
    private const string Department = "Finance Operations";

    private static readonly byte[] FixedKey = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();

    private static FullDeviceReport CreateReport(string department = Department) => new()
    {
        Mode = ReportMode.OnePageSummary,
        LanguageCode = "en-US",
        ComputerName = "CORP-LT-07",
        Core = new CoreInventoryData { ComputerName = "CORP-LT-07", SerialNumber = "PF4X9012-DEMO" },
        Handover = new CorporateHandoverMetadata
        {
            OrganizationName = Organization,
            Department = department,
            AssetTag = "IT-2026-0042",
            TechnicianName = "Demo Technician",
            Notes = $"Laptop returned to {Organization} ({Department}) stock.",
        },
    };

    [Fact]
    public void UnmaskedReportKeepsOrganizationAndDepartment()
    {
        FullDeviceReport report = CreateReport();

        string html = new HtmlReportGenerator().BuildOnePageSummaryHtml(report, new JsonLocalizer("en-US"));

        Assert.Equal(Organization, report.Handover!.OrganizationName);
        Assert.Equal(Department, report.Handover.Department);
        Assert.Contains(Organization, html, StringComparison.Ordinal);
        Assert.Contains(Department, html, StringComparison.Ordinal);
    }

    [Fact]
    public void MaskedReportHidesOrganizationAndDepartmentEverywhere()
    {
        FullDeviceReport report = CreateReport();

        SensitiveDataMasker.Apply(report, FixedKey);

        Assert.Equal(SensitiveDataMasker.MaskedToken, report.Handover!.OrganizationName);
        Assert.Equal(SensitiveDataMasker.MaskedToken, report.Handover.Department);

        var loc = new JsonLocalizer("en-US");
        var html = new HtmlReportGenerator();
        string[] outputs =
        [
            JsonSerializer.Serialize(report),
            html.BuildOnePageSummaryHtml(report, loc),
            html.BuildHtml(report, loc),
            new CsvReportGenerator().BuildCsv(report, loc),
        ];

        foreach (string output in outputs)
        {
            Assert.DoesNotContain(Organization, output, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Department, output, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void ShortDepartmentIsMaskedWhenItIsTheWholeValue()
    {
        FullDeviceReport report = CreateReport(department: "IT");

        SensitiveDataMasker.Apply(report, FixedKey);

        Assert.Equal(SensitiveDataMasker.MaskedToken, report.Handover!.Department);
    }

    [Fact]
    public void DiagnosticRedactorMasksOrganizationAndDepartment()
    {
        Func<string?, string> redact = SensitiveDataMasker.CreateFreeTextRedactor(CreateReport(), FixedKey);

        string line = redact($"Export for {Organization} / {Department} finished.");

        Assert.DoesNotContain(Organization, line, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Department, line, StringComparison.OrdinalIgnoreCase);
    }
}
