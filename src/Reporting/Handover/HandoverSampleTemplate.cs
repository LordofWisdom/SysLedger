using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using ITDeviceReporting.Core.Handover;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.Reporting.Handover;

/// <summary>
/// Builds a plain starter handover template that contains every supported tag. It carries no logo and no
/// organization name; organizations either use it as is or copy its tags into their own Word form.
/// </summary>
public static class HandoverSampleTemplate
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const int EmptyItemRows = 4;

    /// <summary>Writes the starter template into <paramref name="directory"/> with a unique name and returns its path.</summary>
    public static string Save(string directory, ILocalizer loc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(loc);
        Directory.CreateDirectory(directory);

        string stem = PathSecurity.SanitizeFileSegment(loc.Get("handover.sample.fileName"), "SysLedger_Handover_Sample");
        string target = PathSecurity.SafeCombine(directory, stem + ".docx");
        for (int i = 2; File.Exists(target); i++)
        {
            target = PathSecurity.SafeCombine(directory, $"{stem}_{i}.docx");
        }

        using var fs = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        byte[] bytes = Build(loc);
        fs.Write(bytes, 0, bytes.Length);
        return target;
    }

    public static byte[] Build(ILocalizer loc)
    {
        ArgumentNullException.ThrowIfNull(loc);
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "[Content_Types].xml",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>""");
            Add(zip, "_rels/.rels",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>""");
            Add(zip, "word/document.xml", BuildDocument(loc).ToString(SaveOptions.DisableFormatting));
        }

        return ms.ToArray();
    }

    private static XDocument BuildDocument(ILocalizer loc)
    {
        string T(string key) => loc.Get("handover.sample." + key);
        static string Tag(string name) => "{{" + name + "}}";

        var body = new XElement(W + "body",
            Para(T("title"), bold: true, size: 32, center: true),
            Para($"{T("formNo")}: {Tag(HandoverTemplateTags.FormNo)}    {T("date")}: {Tag(HandoverTemplateTags.FormDate)}    {Tag(HandoverTemplateTags.FormType)}", center: true),
            Para(string.Empty),
            FieldTable(
                (T("organization"), Tag(HandoverTemplateTags.Organization)),
                (T("deliveryLocation"), Tag(HandoverTemplateTags.DeliveryLocation)),
                (T("department"), Tag(HandoverTemplateTags.Department)),
                (T("recipient"), Tag(HandoverTemplateTags.RecipientName)),
                (T("recipientTitle"), Tag(HandoverTemplateTags.RecipientTitle)),
                (T("device"), $"{Tag(HandoverTemplateTags.DeviceName)} · {Tag(HandoverTemplateTags.DeviceType)} · {Tag(HandoverTemplateTags.DeviceManufacturer)} {Tag(HandoverTemplateTags.DeviceModel)}"),
                (T("serial"), $"{Tag(HandoverTemplateTags.DeviceSerial)}    {T("assetTag")}: {Tag(HandoverTemplateTags.AssetTag)}"),
                (T("temporaryUntil"), Tag(HandoverTemplateTags.TemporaryUntil)),
                (T("returnReason"), Tag(HandoverTemplateTags.ReturnReason)),
                (T("report"), $"{Tag(HandoverTemplateTags.ReportDate)} · {Tag(HandoverTemplateTags.ReportId)}")),
            Para(string.Empty),
            ItemsTable(loc),
            Para(string.Empty),
            Para($"{T("notes")}: {Tag(HandoverTemplateTags.Notes)}"),
            Para(T("statement")),
            Para(string.Empty),
            SignatureTable(
                (T("signRecipient"), $"{Tag(HandoverTemplateTags.RecipientName)} · {Tag(HandoverTemplateTags.RecipientTitle)}"),
                (T("signTechnician"), $"{Tag(HandoverTemplateTags.TechnicianName)} · {Tag(HandoverTemplateTags.TechnicianTitle)}")),
            new XElement(W + "sectPr",
                new XElement(W + "pgSz", new XAttribute(W + "w", 11906), new XAttribute(W + "h", 16838)),
                new XElement(W + "pgMar",
                    new XAttribute(W + "top", 1000), new XAttribute(W + "right", 1000),
                    new XAttribute(W + "bottom", 1000), new XAttribute(W + "left", 1000),
                    new XAttribute(W + "header", 600), new XAttribute(W + "footer", 600), new XAttribute(W + "gutter", 0))));

        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(W + "document", new XAttribute(XNamespace.Xmlns + "w", W), body));
    }

    private static XElement ItemsTable(ILocalizer loc)
    {
        string T(string key) => loc.Get("handover.sample." + key);
        static string Tag(string name) => "{{" + name + "}}";

        var table = Table();
        table.Add(Row(header: true, T("colNo"), T("colType"), T("colName"), T("colSerial"), T("colQty"), T("colCondition")));
        table.Add(Row(header: false,
            "{{#Items}}" + Tag(HandoverTemplateTags.ItemNo),
            Tag(HandoverTemplateTags.ItemType),
            Tag(HandoverTemplateTags.ItemName),
            Tag(HandoverTemplateTags.ItemSerial),
            Tag(HandoverTemplateTags.ItemQuantity),
            Tag(HandoverTemplateTags.ItemCondition) + "{{/Items}}"));
        for (int i = 0; i < EmptyItemRows; i++)
        {
            table.Add(Row(header: false, "", "", "", "", "", ""));
        }

        return table;
    }

    private static XElement FieldTable(params (string Label, string Value)[] rows)
    {
        var table = Table();
        foreach ((string label, string value) in rows)
        {
            table.Add(new XElement(W + "tr", Cell(label, bold: true, width: 2600), Cell(value, bold: false, width: 7300)));
        }

        return table;
    }

    private static XElement SignatureTable(params (string Label, string Name)[] columns)
    {
        var table = Table();
        table.Add(new XElement(W + "tr", columns.Select(c => Cell(c.Label, bold: true, width: 4950))));
        table.Add(new XElement(W + "tr", columns.Select(c => Cell(c.Name, bold: false, width: 4950))));
        table.Add(new XElement(W + "tr",
            new XElement(W + "trPr", new XElement(W + "trHeight", new XAttribute(W + "val", 900))),
            columns.Select(_ => Cell(string.Empty, bold: false, width: 4950))));
        return table;
    }

    private static XElement Table()
    {
        static XElement Border(string side) => new(W + side,
            new XAttribute(W + "val", "single"), new XAttribute(W + "sz", 4),
            new XAttribute(W + "space", 0), new XAttribute(W + "color", "808080"));

        return new XElement(W + "tbl",
            new XElement(W + "tblPr",
                new XElement(W + "tblW", new XAttribute(W + "w", 5000), new XAttribute(W + "type", "pct")),
                new XElement(W + "tblBorders",
                    Border("top"), Border("left"), Border("bottom"), Border("right"), Border("insideH"), Border("insideV"))));
    }

    private static XElement Row(bool header, params string[] cells) =>
        new(W + "tr", cells.Select(c => Cell(c, header, width: 0)));

    private static XElement Cell(string text, bool bold, int width)
    {
        var tcPr = new XElement(W + "tcPr");
        if (width > 0) tcPr.Add(new XElement(W + "tcW", new XAttribute(W + "w", width), new XAttribute(W + "type", "dxa")));
        return new XElement(W + "tc", tcPr, Para(text, bold));
    }

    private static XElement Para(string text, bool bold = false, int size = 20, bool center = false)
    {
        var pPr = new XElement(W + "pPr", new XElement(W + "spacing", new XAttribute(W + "after", 60)));
        if (center) pPr.Add(new XElement(W + "jc", new XAttribute(W + "val", "center")));

        var rPr = new XElement(W + "rPr");
        if (bold) rPr.Add(new XElement(W + "b"));
        rPr.Add(new XElement(W + "sz", new XAttribute(W + "val", size)));

        var p = new XElement(W + "p", pPr);
        if (text.Length > 0)
        {
            p.Add(new XElement(W + "r", rPr,
                new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text)));
        }

        return p;
    }

    private static void Add(ZipArchive zip, string name, string content)
    {
        ZipArchiveEntry entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using Stream s = entry.Open();
        byte[] bytes = new UTF8Encoding(false).GetBytes(content);
        s.Write(bytes, 0, bytes.Length);
    }
}
