namespace ITDeviceReporting.Core.Models;

public enum ReportArchiveStatus
{
    Available = 0,
    Partial = 1,
    Missing = 2
}

public sealed class ReportArchiveEntry
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public ReportMode Mode { get; set; } = ReportMode.Standard;
    public string LanguageCode { get; set; } = "tr-TR";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public string ComputerName { get; set; } = string.Empty;
    public int? HealthScore { get; set; }
    public string HtmlPath { get; set; } = string.Empty;
    public string PdfPath { get; set; } = string.Empty;
    public string DocxPath { get; set; } = string.Empty;
    public string CsvPath { get; set; } = string.Empty;
    public string JsonPath { get; set; } = string.Empty;
    public string OutputDirectory { get; set; } = string.Empty;

    public ReportArchiveStatus ResolveStatus()
    {
        bool hasHtml = !string.IsNullOrWhiteSpace(HtmlPath) && File.Exists(HtmlPath);
        bool hasPdf = !string.IsNullOrWhiteSpace(PdfPath) && File.Exists(PdfPath);
        bool hasDocx = !string.IsNullOrWhiteSpace(DocxPath) && File.Exists(DocxPath);
        bool hasCsv = !string.IsNullOrWhiteSpace(CsvPath) && File.Exists(CsvPath);
        bool hasJson = !string.IsNullOrWhiteSpace(JsonPath) && File.Exists(JsonPath);

        int expected = 0;
        int existing = 0;
        if (!string.IsNullOrWhiteSpace(HtmlPath)) { expected++; if (hasHtml) existing++; }
        if (!string.IsNullOrWhiteSpace(PdfPath)) { expected++; if (hasPdf) existing++; }
        if (!string.IsNullOrWhiteSpace(DocxPath)) { expected++; if (hasDocx) existing++; }
        if (!string.IsNullOrWhiteSpace(CsvPath)) { expected++; if (hasCsv) existing++; }
        if (!string.IsNullOrWhiteSpace(JsonPath)) { expected++; if (hasJson) existing++; }

        if (expected == 0 || existing == 0) return ReportArchiveStatus.Missing;
        return existing == expected ? ReportArchiveStatus.Available : ReportArchiveStatus.Partial;
    }

    public string FormatSummary
    {
        get
        {
            var list = new List<string>(5);
            if (!string.IsNullOrWhiteSpace(PdfPath) && File.Exists(PdfPath)) list.Add("PDF");
            if (!string.IsNullOrWhiteSpace(HtmlPath) && File.Exists(HtmlPath)) list.Add("HTML");
            if (!string.IsNullOrWhiteSpace(JsonPath) && File.Exists(JsonPath)) list.Add("JSON");
            if (!string.IsNullOrWhiteSpace(DocxPath) && File.Exists(DocxPath)) list.Add("DOCX");
            if (!string.IsNullOrWhiteSpace(CsvPath) && File.Exists(CsvPath)) list.Add("CSV");
            return list.Count > 0 ? string.Join(" · ", list) : "-";
        }
    }
}

public sealed class ReportArchiveIndex
{
    public int SchemaVersion { get; set; } = 1;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;
    public List<ReportArchiveEntry> Reports { get; set; } = [];
}
