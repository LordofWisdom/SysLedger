using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using ITDeviceReporting.Core.Models;

namespace ITDeviceReporting.Tests;

/// <summary>
/// Builds synthetic handover templates and reports in code. No real organization form or person data is used.
/// </summary>
internal static class HandoverTestKit
{
    public static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <summary>A paragraph whose text is split over several runs, like Word does after editing.</summary>
    public static string Para(params string[] runs) =>
        "<w:p>" + string.Concat(runs.Select(r => $"<w:r><w:rPr><w:b/></w:rPr><w:t xml:space=\"preserve\">{Escape(r)}</w:t></w:r>")) + "</w:p>";

    public static string Row(params string[] cells) =>
        "<w:tr>" + string.Concat(cells.Select(c => $"<w:tc>{Para(c)}</w:tc>")) + "</w:tr>";

    public static string Table(params string[] rows) => "<w:tbl>" + string.Concat(rows) + "</w:tbl>";

    /// <summary>
    /// Synthetic equipment handover template: header fields (with a deliberately split tag), an item table with a
    /// header row, one repeated row and <paramref name="emptyRows"/> blank rows, and a signature block.
    /// </summary>
    public static string StandardBody(int emptyRows = 6, string itemRowExtra = "") =>
        Para("EQUIPMENT HANDOVER FORM") +
        Para("DELIVERY: ", "{{Deliv", "eryLocation}}", "  DATE: {{Form.Date}}") +
        Para("FORM NO: {{Device.Name}}") +
        Table(
            [Row("NO", "ITEM", "QTY", "TYPE"),
             Row("{{#Items}}{{Item.No}}", "{{Item.Name}}", "{{Item.Quantity}}", "{{Item.Type}}" + itemRowExtra + "{{/Items}}"),
             .. Enumerable.Range(0, emptyRows).Select(_ => Row("", "", "", ""))]) +
        Para("Delivered by: {{Technician.Name}} / {{Technician.Title}}") +
        Para("Received by: {{Recipient.Name}} / {{Recipient.Title}}");

    public static byte[] BuildDocx(string bodyXml, bool macroContentType = false, bool addVba = false)
    {
        string contentTypes =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
            "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
            "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
            (macroContentType
                ? "<Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.ms-word.document.macroEnabled.main+xml\"/>"
                : "<Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/>") +
            "</Types>";
        string rels =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/>" +
            "</Relationships>";
        string document =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            $"<w:document xmlns:w=\"{W}\"><w:body>{bodyXml}<w:sectPr/></w:body></w:document>";

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(zip, "[Content_Types].xml", contentTypes);
            Write(zip, "_rels/.rels", rels);
            Write(zip, "word/document.xml", document);
            if (addVba) Write(zip, "word/vbaProject.bin", "not really vba");
        }

        return ms.ToArray();
    }

    public static XDocument ReadDocument(byte[] docx)
    {
        using var zip = new ZipArchive(new MemoryStream(docx), ZipArchiveMode.Read);
        using Stream s = zip.GetEntry("word/document.xml")!.Open();
        return XDocument.Load(s);
    }

    public static string DocumentText(byte[] docx) =>
        string.Join("\n", ReadDocument(docx).Descendants(W + "p").Select(p => string.Concat(p.Descendants(W + "t").Select(t => t.Value))));

    public static List<string> TableRowTexts(byte[] docx) =>
        ReadDocument(docx).Descendants(W + "tr")
            .Select(tr => string.Join("|", tr.Elements(W + "tc").Select(tc => string.Concat(tc.Descendants(W + "t").Select(t => t.Value)))))
            .ToList();

    public static FullDeviceReport CreateReport(bool withMonitor = true) => new()
    {
        Mode = ReportMode.Standard,
        LanguageCode = "en-US",
        ComputerName = "CORP-LT-07",
        GeneratedAt = new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.FromHours(3)),
        Core = new CoreInventoryData
        {
            ComputerName = "CORP-LT-07",
            Manufacturer = "LENOVO",
            Model = "ThinkPad X1 Carbon Gen 12",
            SystemSku = "21KC-DEMO",
            DeviceType = "Laptop",
            SerialNumber = "PF4X9012-DEMO",
            SerialVerification = new SerialVerificationResult
            {
                ResolvedSerial = "PF4X9012-DEMO",
                Status = SerialVerificationStatus.Verified,
                Sources = [new SerialSourceReading { Source = "BIOS", CleanedValue = "PF4X9012-DEMO" }],
            },
        },
        Peripherals = new PeripheralInventoryData
        {
            Monitors = withMonitor
                ? [
                    new MonitorDetail { Manufacturer = "LEN", Model = "Internal Panel", IsInternal = true },
                    new MonitorDetail { Manufacturer = "Dell", Model = "P2422H", SerialNumber = "MON-DEMO-001" },
                  ]
                : [],
        },
        Handover = new CorporateHandoverMetadata
        {
            OrganizationName = "Example Holding Ltd",
            Department = "Finance Operations",
            AssetTag = "IT-2026-0042",
            AssignedTo = "Demo User",
            TechnicianName = "Demo Technician",
        },
        Files = new ReportOutputFiles { ReportId = "RPT-DEMO-0001" },
    };

    public static string NewTempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "sysledger-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>Minimal RFC 4180 reader (quoted fields, doubled quotes) for asserting on CSV output.</summary>
    public static List<string[]> ParseCsv(string text)
    {
        var rows = new List<string[]>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool quoted = false;
        text = text.TrimStart('\uFEFF');
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else field.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { row.Add(field.ToString()); field.Clear(); }
            else if (c == '\r') { }
            else if (c == '\n') { row.Add(field.ToString()); field.Clear(); rows.Add([.. row]); row.Clear(); }
            else field.Append(c);
        }

        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add([.. row]); }
        return rows;
    }

    private static void Write(ZipArchive zip, string name, string content)
    {
        using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
        w.Write(content);
    }

    private static string Escape(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}
