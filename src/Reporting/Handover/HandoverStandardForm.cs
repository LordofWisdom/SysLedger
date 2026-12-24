using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using ITDeviceReporting.Core.Handover;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.Reporting.Handover;

public sealed class HandoverStandardFormOptions
{
    public HandoverFormType FormType { get; init; } = HandoverFormType.Assign;

    /// <summary>False when the computer itself is not handed over (for example only a mouse), so its details are not printed.</summary>
    public bool IncludeDeviceDetails { get; init; } = true;

    /// <summary>The asset number is optional; an empty field on the form only raises questions, so it is left out then.</summary>
    public bool IncludeAssetTag { get; init; } = true;

    public bool IncludeNotes { get; init; } = true;

    public HandoverBranding? Branding { get; init; }

    /// <summary>
    /// The organization's own commitment text, one clause per line. Used for assignment, additional and temporary forms;
    /// return and condition forms always use the built-in text because their meaning is different.
    /// </summary>
    public string? CustomTerms { get; init; }
}

/// <summary>
/// Builds the SysLedger standard handover form: logo, form number and reference, parties, device details, equipment
/// table with its total, numbered commitment and three signatures on one A4 page. The result is an ordinary tagged template,
/// so it is filled by the same engine as an organization's own form and can also be saved and edited in Word.
/// </summary>
public static class HandoverStandardForm
{
    public const string TemplateName = "SysLedger Standard Form 2.0";

    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace Wp = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
    private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace Pic = "http://schemas.openxmlformats.org/drawingml/2006/picture";

    private const int PageWidth = 11906;
    private const int PageHeight = 16838;
    private const int SideMargin = 850;
    private const int ContentWidth = PageWidth - (2 * SideMargin);
    private const long EmuPerCm = 360000;
    private const string Navy = "1F3A5F";
    private const string Accent = "2B6CB0";
    private const string Line = "CBD5E1";
    private const string Label = "52647A";
    private const string StripLabel = "C3D3E8";
    private const string HeadFill = "E8EEF5";
    private const string CardFill = "F5F8FC";
    private static readonly string[] DistanceNames = ["distT", "distB", "distL", "distR"];

    /// <summary>Writes an editable copy into <paramref name="directory"/> with a unique name and returns its path.</summary>
    public static string Save(string directory, ILocalizer loc, HandoverStandardFormOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(loc);
        Directory.CreateDirectory(directory);

        string stem = PathSecurity.SanitizeFileSegment(loc.Get("handover.standard.fileName"), "SysLedger_Standard_Form");
        string target = PathSecurity.SafeCombine(directory, stem + ".docx");
        for (int i = 2; File.Exists(target); i++)
        {
            target = PathSecurity.SafeCombine(directory, $"{stem}_{i}.docx");
        }

        byte[] bytes = Build(loc, options);
        using var fs = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        fs.Write(bytes, 0, bytes.Length);
        return target;
    }

    public static byte[] Build(ILocalizer loc, HandoverStandardFormOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(loc);
        options ??= new HandoverStandardFormOptions();

        byte[]? logo = Usable(options.Branding?.LogoPng);

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "[Content_Types].xml",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Default Extension="png" ContentType="image/png"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/><Override PartName="/word/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml"/><Override PartName="/word/settings.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.settings+xml"/><Override PartName="/word/footer1.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.footer+xml"/></Types>""");
            Add(zip, "_rels/.rels",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>""");
            Add(zip, "word/_rels/document.xml.rels", Relationships(
                ("rId1", "styles", "styles.xml"),
                ("rId2", "settings", "settings.xml"),
                ("rId3", "footer", "footer1.xml"),
                logo is null ? default : ("rId4", "image", "media/logo.png")));
            Add(zip, "word/styles.xml", Xml(Styles(loc.LanguageCode)));
            Add(zip, "word/settings.xml", Xml(Settings()));
            Add(zip, "word/footer1.xml", Xml(Footer(loc)));
            if (logo is not null) AddBytes(zip, "word/media/logo.png", logo);
            Add(zip, "word/document.xml", Xml(Document(loc, options, logo)));
        }

        return ms.ToArray();
    }

    /// <summary>The numbered commitment clauses that will be printed for the given form type.</summary>
    public static IReadOnlyList<string> Terms(ILocalizer loc, HandoverFormType type, string? customTerms = null)
    {
        ArgumentNullException.ThrowIfNull(loc);
        bool delivery = type is HandoverFormType.Assign or HandoverFormType.Additional or HandoverFormType.Temporary;
        string text = delivery && !string.IsNullOrWhiteSpace(customTerms)
            ? customTerms
            : loc.Get("handover.standard.terms." + type switch
            {
                HandoverFormType.Additional => "additional",
                HandoverFormType.Temporary => "temporary",
                HandoverFormType.Return or HandoverFormType.TemporaryReturn => "return",
                HandoverFormType.ConditionReport => "condition",
                _ => "assign",
            });
        return text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(CleanText)
            .Where(s => s.Length > 0)
            .ToList();
    }

    private static XElement Document(ILocalizer loc, HandoverStandardFormOptions options, byte[]? logo)
    {
        string T(string key) => loc.Get("handover.standard." + key);
        HandoverFormType type = options.FormType;
        bool isReturn = HandoverFormRules.IsReturn(type);

        var body = new XElement(W + "body",
            TitleBlock(loc, logo),
            Gap(140),
            MetaStrip(loc, options.IncludeAssetTag),
            Gap(140),
            PartyCards(loc, type, isReturn));

        if (options.IncludeDeviceDetails)
        {
            body.Add(Section(T("section.device")), DeviceTable(loc));
        }

        body.Add(
            Section(T(isReturn ? "section.itemsReturned" : type == HandoverFormType.ConditionReport ? "section.itemsChecked" : "section.items")),
            ItemsTable(loc, type),
            Para([(string.Format(CultureInfo.InvariantCulture, T("total"), Tag(HandoverTemplateTags.ItemsCount)), true, Navy)], size: 17, before: 50, align: "right"));
        if (options.IncludeNotes)
        {
            body.Add(Para([(T("notes") + ": ", true, Label), (Tag(HandoverTemplateTags.Notes), false, null)], size: 18, before: 20));
        }

        body.Add(Section(T(isReturn || type == HandoverFormType.ConditionReport ? "section.termsReturn" : "section.terms")));
        int n = 0;
        foreach (string clause in Terms(loc, type, options.CustomTerms))
        {
            n++;
            body.Add(Tabbed(Para([(n.ToString(CultureInfo.InvariantCulture) + ".", true, Accent), ("\t" + clause, false, null)], size: 18, after: 36, align: "both"), 340));
        }

        body.Add(
            Gap(160),
            SignatureCards(loc, isReturn),
            Gap(20),
            new XElement(W + "sectPr",
                new XElement(W + "footerReference", At("type", "default"), new XAttribute(R + "id", "rId3")),
                new XElement(W + "pgSz", At("w", PageWidth), At("h", PageHeight)),
                new XElement(W + "pgMar", At("top", 680), At("right", SideMargin), At("bottom", 760), At("left", SideMargin),
                    At("header", 340), At("footer", 380), At("gutter", 0))));

        return Root("document", body);
    }

    /// <summary>Logo (or the organization's name) on the left, the form title on the right.</summary>
    private static XElement TitleBlock(ILocalizer loc, byte[]? logo)
    {
        const int left = 4300;
        const int right = ContentWidth - left;
        XElement brand = logo is null
            ? Para([(Tag(HandoverTemplateTags.Organization), true, Navy)], size: 26)
            : new XElement(W + "p", PPr(0, 0), new XElement(W + "r", Picture("rId4", 1, loc.Get("handover.standard.logoAlt"), logo, 6.4, 1.9)));

        var title = new List<XElement> { Para([(Tag(HandoverTemplateTags.FormType), true, Navy)], size: 38, align: "right") };
        if (logo is not null) title.Add(Para([(Tag(HandoverTemplateTags.Organization), false, Label)], size: 19, align: "right"));

        return Table([left, right], null, 0,
            Row(0, Cell(left, [brand], vAlign: "center"), Cell(right, title, vAlign: "center")));
    }

    /// <summary>Dark strip with what identifies the paper: form number, date, reference and, when there is one, the asset number.</summary>
    private static XElement MetaStrip(ILocalizer loc, bool assetTag)
    {
        var fields = new List<(string Key, string Tag)>
        {
            ("formNo", HandoverTemplateTags.FormNo), ("date", HandoverTemplateTags.FormDate), ("reference", HandoverTemplateTags.FormReference),
        };
        if (assetTag) fields.Add(("assetTag", HandoverTemplateTags.AssetTag));

        int width = ContentWidth / fields.Count;
        return Table(fields.Select(_ => width).ToArray(), null, 170,
            Row(0, fields.Select(f => Cell(width,
            [
                Para([(loc.Get("handover.standard." + f.Key), false, StripLabel)], size: 15, before: 60),
                Para([(Tag(f.Tag), true, "FFFFFF")], size: 21, after: 70),
            ], Navy)).ToArray()));
    }

    private static XElement PartyCards(ILocalizer loc, HandoverFormType type, bool isReturn)
    {
        string T(string key) => loc.Get("handover.standard." + key);
        var recipient = new List<(string, string)>
        {
            (T("recipientTitle"), HandoverTemplateTags.RecipientTitle), (T("department"), HandoverTemplateTags.Department),
        };
        if (type == HandoverFormType.Temporary) recipient.Add((T("temporaryUntil"), HandoverTemplateTags.TemporaryUntil));
        if (isReturn) recipient.Add((T("returnReason"), HandoverTemplateTags.ReturnReason));
        List<(string, string)> technician =
        [
            (T("recipientTitle"), HandoverTemplateTags.TechnicianTitle), (T("organization"), HandoverTemplateTags.Organization),
            (T("deliveryLocation"), HandoverTemplateTags.DeliveryLocation),
        ];

        // Same order as the signatures: whoever hands the equipment over comes first.
        const int gap = 220;
        const int card = (ContentWidth - gap) / 2;
        XElement recipientCard = Card(T(isReturn ? "sign.returnedBy" : "sign.receivedBy"), HandoverTemplateTags.RecipientName, recipient);
        XElement technicianCard = Card(T(isReturn ? "sign.receivedBy" : "sign.deliveredBy"), HandoverTemplateTags.TechnicianName, technician);
        return Table([card, gap, card], null, 170,
            Row(0, isReturn ? recipientCard : technicianCard, Cell(gap, [Para([], size: 4)]), isReturn ? technicianCard : recipientCard));

        static XElement Card(string role, string name, List<(string Label, string Tag)> lines) => Cell(card,
            [
                Para([(role, true, Accent)], size: 15, before: 80, after: 10),
                Para([(Tag(name), true, Navy)], size: 24, after: 40),
                .. lines.Select((l, i) => Tabbed(Para([(l.Label, false, Label), ("\t" + Tag(l.Tag), false, null)], size: 18, after: i == lines.Count - 1 ? 90 : 14), 1300)),
            ],
            CardFill, borders: [Border("left", Accent, 24)]);
    }

    /// <summary>Make, model and serial as a headline; the details below as label-over-value pairs, so long values stay on one line.</summary>
    private static XElement DeviceTable(ILocalizer loc)
    {
        string T(string key) => loc.Get("handover.standard." + key);
        const int half = ContentWidth / 2;
        XElement Pair(string label, string tag) => Cell(half,
            [Para([(label, false, Label)], size: 15, before: 36), Para([(Tag(tag), false, null)], size: 18, after: 36)],
            borders: [Border("bottom", Line, 4)]);

        return Table([half, half], null, 85,
            Row(0,
                Cell(half, [Para([(Tag(HandoverTemplateTags.DeviceDescription), true, null), ("  ·  " + Tag(HandoverTemplateTags.DeviceType), false, Label)], size: 20, before: 30, after: 50)],
                    vAlign: "center", borders: [Border("bottom", Line, 4)]),
                Cell(half, [Para([(T("serial") + "  ", false, Label), (Tag(HandoverTemplateTags.DeviceSerial), true, null)], size: 20, before: 30, after: 50)],
                    vAlign: "center", borders: [Border("bottom", Line, 4)])),
            Row(0, Pair(T("cpu"), HandoverTemplateTags.DeviceCpu), Pair(T("ram"), HandoverTemplateTags.DeviceRam)),
            Row(0, Pair(T("gpu"), HandoverTemplateTags.DeviceGpu), Pair(T("storage"), HandoverTemplateTags.DeviceStorage)),
            Row(0, Pair(T("os"), HandoverTemplateTags.DeviceOs), Pair(T("deviceName"), HandoverTemplateTags.DeviceName)));
    }

    private static XElement ItemsTable(ILocalizer loc, HandoverFormType type)
    {
        string T(string key) => loc.Get("handover.standard." + key);

        (string Head, string Value, int Width, bool Center)[] columns = type == HandoverFormType.ConditionReport
            ?
            [
                (T("colNo"), Tag(HandoverTemplateTags.ItemNo), 560, true),
                (T("colName"), Tag(HandoverTemplateTags.ItemDescription), 2900, false),
                (T("colSerial"), Tag(HandoverTemplateTags.ItemSerial), 1700, false),
                (T("colCondition"), Tag(HandoverTemplateTags.ItemCondition), 1100, true),
                (T("colDamage"), Tag(HandoverTemplateTags.ItemConditionNote), 2546, false),
                (T("colPhoto"), string.Empty, ContentWidth - 560 - 2900 - 1700 - 1100 - 2546, true),
            ]
            :
            [
                (T("colNo"), Tag(HandoverTemplateTags.ItemNo), 560, true),
                (T("colType"), Tag(HandoverTemplateTags.ItemType), 1700, false),
                (T("colName"), Tag(HandoverTemplateTags.ItemDescription), 3900, false),
                (T("colSerial"), Tag(HandoverTemplateTags.ItemSerial), 2046, false),
                (T("colQty"), Tag(HandoverTemplateTags.ItemQuantity), 750, true),
                (T("colCondition"), Tag(HandoverTemplateTags.ItemCondition), ContentWidth - 560 - 1700 - 3900 - 2046 - 750, true),
            ];

        XElement head = Row(0, columns.Select(c =>
            Cell(c.Width, [Para([(c.Head, true, Navy)], size: 17, before: 50, after: 50, align: c.Center ? "center" : null)], HeadFill, "center")).ToArray());
        head.Element(W + "trPr")!.Add(new XElement(W + "tblHeader"));

        // No blank rows: together with the printed total, nothing can be added to a signed form unnoticed.
        XElement item = Row(370, columns.Select((c, i) =>
        {
            string text = (i == 0 ? "{{#Items}}" : string.Empty) + c.Value + (i == columns.Length - 1 ? "{{/Items}}" : string.Empty);
            return Cell(c.Width, [Para([(text, false, null)], size: 18, before: 40, after: 40, align: c.Center ? "center" : null)], vAlign: "center");
        }).ToArray());

        return Table(columns.Select(c => c.Width).ToArray(), [Border("top", Navy, 8), Border("bottom", Navy, 8), Border("insideH", Line, 4)], 85, head, item);
    }

    private static XElement SignatureCards(ILocalizer loc, bool isReturn)
    {
        string T(string key) => loc.Get("handover.standard." + key);
        (string Role, string Name, string Title) technician = (T(isReturn ? "sign.receivedBy" : "sign.deliveredBy"), Tag(HandoverTemplateTags.TechnicianName), Tag(HandoverTemplateTags.TechnicianTitle));
        (string Role, string Name, string Title) recipient = (T(isReturn ? "sign.returnedBy" : "sign.receivedBy"), Tag(HandoverTemplateTags.RecipientName), Tag(HandoverTemplateTags.RecipientTitle));
        (string Role, string Name, string Title)[] parties =
            [isReturn ? recipient : technician, isReturn ? technician : recipient, (T("sign.approvedBy"), string.Empty, string.Empty)];

        const int gap = 160;
        const int card = (ContentWidth - (2 * gap)) / 3;
        XElement Line(string label, string value) =>
            Tabbed(Para([(T(label), false, Label), ("\t" + value, label == "sign.name", null)], size: 17, after: 24), 950);
        XElement Card((string Role, string Name, string Title) p) => Cell(card,
            [
                Para([(p.Role, true, Navy)], size: 17, before: 80, after: 70),
                Line("sign.name", p.Name), Line("sign.title", p.Title), Line("sign.date", "....... / ....... / .............."), Line("sign.signature", string.Empty),
            ],
            borders: [Border("top", Navy, 18), Border("left", HandoverStandardForm.Line, 4), Border("bottom", HandoverStandardForm.Line, 4), Border("right", HandoverStandardForm.Line, 4)]);

        return Table([card, gap, card, gap, card], null, 130,
            Row(2150, Card(parties[0]), Cell(gap, [Para([], size: 4)]), Card(parties[1]), Cell(gap, [Para([], size: 4)]), Card(parties[2])));
    }

    private static XElement Footer(ILocalizer loc)
    {
        static XElement Run(params object[] content) => new(W + "r", RPr(false, "7A8899", 15), content);
        static IEnumerable<XElement> Field(string code) =>
        [
            Run(new XElement(W + "fldChar", At("fldCharType", "begin"))),
            Run(new XElement(W + "instrText", new XAttribute(XNamespace.Xml + "space", "preserve"), $" {code} ")),
            Run(new XElement(W + "fldChar", At("fldCharType", "separate"))),
            Run(new XElement(W + "t", "1")),
            Run(new XElement(W + "fldChar", At("fldCharType", "end"))),
        ];
        static XElement Text(string s) => Run(new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), s));

        string report = loc.Get("handover.standard.report");
        var p = new XElement(W + "p", PPr(0, 0, "center"),
            Text($"{Tag(HandoverTemplateTags.FormNo)} · {Tag(HandoverTemplateTags.FormReference)} · {report}: {Tag(HandoverTemplateTags.ReportDate)} {Tag(HandoverTemplateTags.ReportId)} · "),
            Field("PAGE"), Text(" / "), Field("NUMPAGES"));
        return Root("ftr", p);
    }

    /// <summary>Marks the file as a current Word document, so Word does not open it in compatibility mode.</summary>
    private static XElement Settings() => new(W + "settings",
        new XAttribute(XNamespace.Xmlns + "w", W),
        new XElement(W + "compat", new XElement(W + "compatSetting",
            At("name", "compatibilityMode"), At("uri", "http://schemas.microsoft.com/office/word"), At("val", 15))));

    private static XElement Styles(string language) => new(W + "styles",
        new XAttribute(XNamespace.Xmlns + "w", W),
        new XElement(W + "docDefaults",
            new XElement(W + "rPrDefault", new XElement(W + "rPr",
                new XElement(W + "rFonts", At("ascii", "Calibri"), At("hAnsi", "Calibri"), At("cs", "Calibri")),
                new XElement(W + "sz", At("val", 18)),
                new XElement(W + "lang", At("val", language)))),
            new XElement(W + "pPrDefault", new XElement(W + "pPr", new XElement(W + "spacing", At("after", 0), At("line", 240), At("lineRule", "auto"))))),
        new XElement(W + "style", At("type", "paragraph"), At("default", "1"), At("styleId", "Normal"), new XElement(W + "name", At("val", "Normal"))),
        new XElement(W + "style", At("type", "paragraph"), At("styleId", "Heading1"),
            new XElement(W + "name", At("val", "heading 1")), new XElement(W + "basedOn", At("val", "Normal")),
            new XElement(W + "pPr", new XElement(W + "keepNext"), new XElement(W + "outlineLvl", At("val", 0)))));

    private static XElement Section(string title)
    {
        XElement p = Para([(title, true, Navy)], size: 19, before: 190, after: 70, keepNext: true);
        p.Element(W + "pPr")!.AddFirst(new XElement(W + "pStyle", At("val", "Heading1")));
        return p;
    }

    private static XElement Gap(int height) => new(W + "p",
        new XElement(W + "pPr", new XElement(W + "spacing", At("before", 0), At("after", 0), At("line", height), At("lineRule", "exact"))));

    private static XElement Para((string Text, bool Bold, string? Color)[] runs, int size, int before = 0, int after = 0, string? align = null, bool keepNext = false)
    {
        var p = new XElement(W + "p", PPr(before, after, align, keepNext));
        foreach ((string text, bool bold, string? color) in runs)
        {
            if (text.Length == 0) continue;
            var r = new XElement(W + "r", RPr(bold, color, size));
            string rest = text;
            if (rest[0] == '\t')
            {
                r.Add(new XElement(W + "tab"));
                rest = rest[1..];
            }

            r.Add(new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), rest));
            p.Add(r);
        }

        return p;
    }

    /// <summary>Lets the text after the tab wrap under itself instead of under the label.</summary>
    private static XElement Tabbed(XElement p, int position)
    {
        XElement spacing = p.Element(W + "pPr")!.Element(W + "spacing")!;
        spacing.AddBeforeSelf(new XElement(W + "tabs", new XElement(W + "tab", At("val", "left"), At("pos", position))));
        spacing.AddAfterSelf(new XElement(W + "ind", At("left", position), At("hanging", position)));
        return p;
    }

    private static XElement PPr(int before, int after, string? align = null, bool keepNext = false)
    {
        var pPr = new XElement(W + "pPr");
        if (keepNext) pPr.Add(new XElement(W + "keepNext"));
        pPr.Add(new XElement(W + "spacing", At("before", before), At("after", after)));
        if (align is not null) pPr.Add(new XElement(W + "jc", At("val", align)));
        return pPr;
    }

    private static XElement RPr(bool bold, string? color, int size)
    {
        var rPr = new XElement(W + "rPr");
        if (bold) rPr.Add(new XElement(W + "b"));
        if (color is not null) rPr.Add(new XElement(W + "color", At("val", color)));
        rPr.Add(new XElement(W + "sz", At("val", size)));
        return rPr;
    }

    private static XElement Cell(int width, IEnumerable<XElement> content, string? fill = null, string? vAlign = null, XElement[]? borders = null)
    {
        var tcPr = new XElement(W + "tcPr", new XElement(W + "tcW", At("w", width), At("type", "dxa")));
        if (borders is not null) tcPr.Add(new XElement(W + "tcBorders", borders));
        if (fill is not null) tcPr.Add(new XElement(W + "shd", At("val", "clear"), At("color", "auto"), At("fill", fill)));
        if (vAlign is not null) tcPr.Add(new XElement(W + "vAlign", At("val", vAlign)));
        return new XElement(W + "tc", tcPr, content);
    }

    private static XElement Row(int minHeight, params XElement[] cells)
    {
        var trPr = new XElement(W + "trPr", new XElement(W + "cantSplit"));
        if (minHeight > 0) trPr.Add(new XElement(W + "trHeight", At("val", minHeight), At("hRule", "atLeast")));
        return new XElement(W + "tr", trPr, cells);
    }

    private static XElement Table(int[] widths, XElement[]? borders, int sidePadding, params XElement[] rows) => new(W + "tbl",
        new XElement(W + "tblPr",
            new XElement(W + "tblW", At("w", widths.Sum()), At("type", "dxa")),
            borders is null ? null : new XElement(W + "tblBorders", borders),
            new XElement(W + "tblLayout", At("type", "fixed")),
            new XElement(W + "tblCellMar",
                new XElement(W + "left", At("w", sidePadding), At("type", "dxa")),
                new XElement(W + "right", At("w", sidePadding), At("type", "dxa")))),
        new XElement(W + "tblGrid", widths.Select(w => new XElement(W + "gridCol", At("w", w)))),
        rows);

    private static XElement Border(string side, string color, int size) =>
        new(W + side, At("val", "single"), At("sz", size), At("space", 0), At("color", color));

    private static XElement Picture(string relationId, int id, string description, byte[] png, double maxWidthCm, double maxHeightCm)
    {
        HandoverBrandingStore.TryReadPngSize(png, out int w, out int h);
        double scale = Math.Min(maxWidthCm / w, maxHeightCm / h);
        long cx = Math.Max(1, (long)(w * scale * EmuPerCm));
        long cy = Math.Max(1, (long)(h * scale * EmuPerCm));

        var graphic = new XElement(A + "graphic",
            new XElement(A + "graphicData", new XAttribute("uri", Pic.NamespaceName),
                new XElement(Pic + "pic",
                    new XElement(Pic + "nvPicPr",
                        new XElement(Pic + "cNvPr", new XAttribute("id", id), new XAttribute("name", $"Logo {id}")),
                        new XElement(Pic + "cNvPicPr")),
                    new XElement(Pic + "blipFill",
                        new XElement(A + "blip", new XAttribute(R + "embed", relationId)),
                        new XElement(A + "stretch", new XElement(A + "fillRect"))),
                    new XElement(Pic + "spPr",
                        new XElement(A + "xfrm",
                            new XElement(A + "off", new XAttribute("x", 0), new XAttribute("y", 0)),
                            new XElement(A + "ext", new XAttribute("cx", cx), new XAttribute("cy", cy))),
                        new XElement(A + "prstGeom", new XAttribute("prst", "rect"), new XElement(A + "avLst"))))));
        var extent = new XElement(Wp + "extent", new XAttribute("cx", cx), new XAttribute("cy", cy));
        var docPr = new XElement(Wp + "docPr", new XAttribute("id", id), new XAttribute("name", $"Logo {id}"), new XAttribute("descr", description));
        var zero = DistanceNames.Select(n => new XAttribute(n, 0));

        return new XElement(W + "drawing", new XElement(Wp + "inline", zero, extent, docPr, new XElement(Wp + "cNvGraphicFramePr"), graphic));
    }

    private static XElement Root(string name, params object[] content) => new(W + name,
        new XAttribute(XNamespace.Xmlns + "w", W), new XAttribute(XNamespace.Xmlns + "r", R),
        new XAttribute(XNamespace.Xmlns + "wp", Wp), new XAttribute(XNamespace.Xmlns + "a", A),
        new XAttribute(XNamespace.Xmlns + "pic", Pic), content);

    private static string Relationships(params (string Id, string Kind, string Target)[] items)
    {
        XNamespace ns = "http://schemas.openxmlformats.org/package/2006/relationships";
        return Xml(new XElement(ns + "Relationships", items.Where(i => i.Id is not null).Select(i => new XElement(ns + "Relationship",
            new XAttribute("Id", i.Id),
            new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/" + i.Kind),
            new XAttribute("Target", i.Target)))));
    }

    private static byte[]? Usable(byte[]? png) =>
        png is { Length: > 0 } && HandoverBrandingStore.TryReadPngSize(png, out _, out _) ? png : null;

    private static string CleanText(string value) => new(value.Where(c => c == '\t' || XmlConvert.IsXmlChar(c)).ToArray());

    private static XAttribute At(string name, object value) => new(W + name, value);

    private static string Tag(string name) => "{{" + name + "}}";

    private static string Xml(XElement root) =>
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""" + root.ToString(SaveOptions.DisableFormatting);

    private static void Add(ZipArchive zip, string name, string content) => AddBytes(zip, name, new UTF8Encoding(false).GetBytes(content));

    private static void AddBytes(ZipArchive zip, string name, byte[] bytes)
    {
        using Stream s = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
        s.Write(bytes, 0, bytes.Length);
    }
}
