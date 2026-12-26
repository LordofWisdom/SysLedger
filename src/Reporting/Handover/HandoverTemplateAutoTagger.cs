using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ITDeviceReporting.Core.Handover;

namespace ITDeviceReporting.Reporting.Handover;

public sealed class HandoverAutoTagResult
{
    public byte[] Docx { get; init; } = [];

    /// <summary>Tag names that were placed, without duplicates.</summary>
    public SortedSet<string> Tags { get; init; } = new(StringComparer.Ordinal);

    public bool Changed => Tags.Count > 0;
}

/// <summary>
/// Turns an ordinary Word handover form (no tags) into a template: it recognizes common Turkish and English labels such
/// as "FORM NO:", "TARİH:", "Teslim Alanın Adı Soyadı:" and the equipment table header, and writes the matching tags next
/// to them. Works on a copy; the organization's layout, logo and wording stay as they are. Anything that is not
/// recognized with certainty is left alone.
/// </summary>
public static partial class HandoverTemplateAutoTagger
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private const int MaxLabelParagraph = 400;
    private const int MaxOldValue = 80;
    private static readonly string[] PersonLabels = ["name", "title", "party", "recipient", "technician"];

    // A right indent this wide (twips) is used by some forms to push "Name: Title: Signature:" onto separate lines.
    private const int WrapIndent = 1000;
    private const char LineBreak = '\n';

    private enum Party
    {
        Recipient,
        Technician,
        Approver
    }

    // Labels are matched on folded text (upper case, Turkish letters mapped to ASCII, same length as the original).
    // Longer alternatives come first. Group names are the meaning of the label.
    private const string LabelPattern =
        @"(?<![A-Z0-9])(?:" +
        @"(?<formno>FORM NUMARASI|FORM NUMBER|FORM NO|BELGE NO)|" +
        @"(?<location>TESLIM YERI|DELIVERY LOCATION|DELIVERY|LOKASYON|LOCATION)|" +
        @"(?<date>TESLIM TARIHI|FORM TARIHI|TARIHI|TARIH|FORM DATE|DATE)|" +
        @"(?<period>GECICI TESLIM SURESI)|" +
        @"(?<recipient>PERSONEL(?:IN)?\s*ADI\s*(?:-|/)?\s*SOYADI|CALISAN(?:IN)?\s*ADI\s*SOYADI|EMPLOYEE NAME|EMPLOYEE|RECIPIENT)|" +
        @"(?<technician>HANDED OVER BY|DELIVERED BY|ISSUED BY)|" +
        @"(?<party>TESLIM ALAN(?:IN)?|TESLIM EDEN(?:IN)?|IADE EDEN(?:IN)?|RECEIVED BY|RETURNED BY)|" +
        @"(?<name>ADI\s*(?:-|/)?\s*SOYADI|AD\s*(?:-|/)?\s*SOYAD|FULL NAME|NAME)|" +
        @"(?<title>UNVANI|UNVAN|GOREVI|JOB TITLE|TITLE)|" +
        @"(?<department>DEPARTMANI|DEPARTMAN|DEPARTMENT|BIRIMI)|" +
        @"(?<reason>IADE GEREKCESI|IADE NEDENI|RETURN REASON|REASON FOR RETURN)|" +
        @"(?<organization>KURUM ADI|KURUM|SIRKET|FIRMA|ORGANIZATION|COMPANY)|" +
        @"(?<device>BILGISAYAR ADI|CIHAZ ADI|DEVICE NAME|COMPUTER NAME)|" +
        @"(?<serial>SERI NUMARASI|SERI NO|SERIAL NUMBER|SERIAL NO)|" +
        @"(?<asset>DEMIRBAS NUMARASI|DEMIRBAS NO|ASSET TAG)|" +
        @"(?<notes>NOTLAR|ACIKLAMA|NOTES)|" +
        @"(?<stop>IMZASI|IMZA|SIGNATURE|ORTAK KULLANIM ALANI|TELEFON|SICIL NO|DURUM|PHONE|NOT)" +
        @")(?<colon>\s*:)";

    [GeneratedRegex(LabelPattern, RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LabelRegex();

    [GeneratedRegex(@"\s{3,}(?=[^:\s][^:]{1,40}:)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex GapBeforeOtherLabelRegex();

    [GeneratedRegex(@"TESLIM ALAN|TESLIM EDEN|IADE EDEN|RECEIVED BY|HANDED OVER BY|DELIVERED BY|ISSUED BY|RETURNED BY|IT SORUMLUSU|TEKNISYEN|PERSONEL(?=\s*ADI)|ONAYI|ONAYLAYAN|APPROVED BY",
        RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PartyRegex();

    public static HandoverAutoTagResult Apply(byte[] docx)
    {
        ArgumentNullException.ThrowIfNull(docx);
        var tags = new SortedSet<string>(StringComparer.Ordinal);
        bool dateDone = false;
        bool tableDone = false;

        byte[] result = DocxTemplateEngine.Rewrite(docx, doc =>
        {
            tableDone = tableDone || TagItemsTable(doc, tags);
            string all = Fold(string.Concat(doc.Descendants(W + "t").Select(t => t.Value)));
            bool isReturnForm = all.Contains("IADE EDEN", StringComparison.Ordinal) || all.Contains("RETURNED BY", StringComparison.Ordinal);
            var party = Party.Recipient;
            var columns = new PartyColumns(isReturnForm);
            List<Party> sideBySide = [];
            foreach (XElement p in doc.Descendants(W + "p").ToList())
            {
                party = TagParagraph(p, columns.Find(p) ?? party, isReturnForm, tags, ref dateDone, ref sideBySide);
            }
        });

        return new HandoverAutoTagResult { Docx = tags.Count > 0 ? result : docx, Tags = tags };
    }

    private static Party TagParagraph(XElement p, Party party, bool isReturnForm, SortedSet<string> tags, ref bool dateDone, ref List<Party> sideBySide)
    {
        List<XElement> texts = DocxTemplateEngine.OwnTexts(p);
        string raw = string.Concat(texts.Select(t => t.Value));
        if (raw.Length is 0 or > MaxLabelParagraph || raw.Contains("{{", StringComparison.Ordinal)) return party;

        string folded = Fold(raw);
        List<(int Index, Party Party)> parties = PartyRegex().Matches(folded).Select(m => (m.Index, ResolveParty(m.Value, isReturnForm))).ToList();
        MatchCollection labels = LabelRegex().Matches(folded);

        // "Teslim Eden      Teslim Alan" on one line and "Adı Soyadı:      Adı Soyadı:" on the next ones.
        if (parties.Count > 0) sideBySide = parties.Select(x => x.Party).ToList();
        List<Party> above = parties.Count == 0 && sideBySide.Distinct().Count() > 1 ? sideBySide : [];
        var edits = new List<(int Start, int End, string Tag)>();
        XElement? wrapIndent = labels.Count > 0 ? FindWrapIndent(p) : null;
        List<int> breaks = wrapIndent is null ? [] : BreakPositions(p, texts);

        for (int i = 0; i < labels.Count; i++)
        {
            Match m = labels[i];
            if (wrapIndent is not null && m.Index > 0)
            {
                // The label was on its own line only because the text wrapped there; make that a real line break.
                int previousEnd = i == 0 ? 0 : labels[i - 1].Index + labels[i - 1].Length;
                if (!breaks.Any(b => b >= previousEnd && b <= m.Index)) edits.Add((m.Index, m.Index, LineBreak.ToString()));
            }

            int start = m.Index + m.Length;
            int end = i + 1 < labels.Count ? PartyStart(parties, labels[i + 1].Index, start) : raw.Length;
            Match gap = GapBeforeOtherLabelRegex().Match(folded, start, end - start);
            if (gap.Success) end = gap.Index;

            // Keep the spaces around the value: forms often use them to align the next label.
            while (end > start && char.IsWhiteSpace(raw[end - 1])) end--;
            int valueStart = start;
            while (valueStart < end && char.IsWhiteSpace(raw[valueStart])) valueStart++;
            string value = raw[valueStart..end];

            List<Match> sameLabel = labels.Where(l => l.Value == m.Value).ToList();
            if (above.Count > 0 && sameLabel.Count == above.Count) party = above[sameLabel.IndexOf(m)];

            Party current = parties.Where(x => x.Index <= m.Index).Select(x => (Party?)x.Party).LastOrDefault() ?? party;
            string? tag = Resolve(m, current, IsBlank(value), ref dateDone, inFallback: p.Ancestors(Mc + "Fallback").Any());
            if (tag is null) continue;

            // A sentence after the name of a party is printed text, not somebody's name.
            bool person = PersonLabels.Any(g => m.Groups[g].Success);
            if (person && value.Length > MaxOldValue && !IsBlank(value)) continue;

            string insert = m.Groups["period"].Success
                ? "{{" + HandoverTemplateTags.FormDate + "}} – {{" + HandoverTemplateTags.TemporaryUntil + "}}"
                : "{{" + tag + "}}";

            // "Label | value": the cell on the right is the place for the value, also when an old one is still in it.
            if (value.Length == 0 && i == labels.Count - 1 && ValueCellToTheRight(p, m) is { } target)
            {
                bool printed = m.Groups["location"].Success || m.Groups["organization"].Success || m.Groups["notes"].Success;
                if (printed && !IsBlank(CellText(target))) continue;
                SetCellText(target, insert, p);
            }
            else
            {
                edits.Add((valueStart, end, valueStart == start ? " " + insert : insert));
            }

            tags.Add(tag);
        }

        for (int i = edits.Count - 1; i >= 0; i--) ReplaceRange(texts, edits[i].Start, edits[i].End, edits[i].Tag);
        if (wrapIndent is not null && edits.Any(e => e.Tag.Contains("{{", StringComparison.Ordinal)))
        {
            wrapIndent.Attribute(W + "right")?.Remove();
            wrapIndent.Attribute(W + "end")?.Remove();
        }

        foreach (XElement t in texts) SplitAtLineBreaks(t);
        return parties.Count > 0 ? parties[^1].Party : party;
    }

    private static XElement? FindWrapIndent(XElement p)
    {
        XElement? ind = p.Element(W + "pPr")?.Element(W + "ind");
        string? right = (string?)ind?.Attribute(W + "right") ?? (string?)ind?.Attribute(W + "end");
        return int.TryParse(right, NumberStyles.Integer, CultureInfo.InvariantCulture, out int twips) && twips >= WrapIndent ? ind : null;
    }

    /// <summary>Text positions of the line breaks and tabs that the paragraph already has.</summary>
    private static List<int> BreakPositions(XElement p, List<XElement> texts)
    {
        var own = texts.ToHashSet();
        var result = new List<int>();
        int position = 0;
        foreach (XElement e in p.Descendants())
        {
            if (own.Contains(e)) position += e.Value.Length;
            else if (e.Name == W + "br" || (e.Name == W + "tab" && e.Parent?.Name == W + "r")) result.Add(position);
        }

        return result;
    }

    private static void SplitAtLineBreaks(XElement t)
    {
        if (!t.Value.Contains(LineBreak)) return;
        string[] parts = t.Value.Split(LineBreak);
        var nodes = new List<XElement>();
        for (int i = 0; i < parts.Length; i++)
        {
            if (i > 0) nodes.Add(new XElement(W + "br"));
            nodes.Add(new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), i < parts.Length - 1 ? parts[i].TrimEnd() : parts[i]));
        }

        t.ReplaceWith(nodes);
    }

    private static string? Resolve(Match m, Party party, bool blank, ref bool dateDone, bool inFallback)
    {
        if (m.Groups["formno"].Success) return HandoverTemplateTags.FormNo;
        if (m.Groups["date"].Success)
        {
            // Only the first date is the form date; dates next to signatures are written by hand.
            if (dateDone && !inFallback) return null;
            dateDone = true;
            return HandoverTemplateTags.FormDate;
        }

        if (m.Groups["period"].Success) return HandoverTemplateTags.TemporaryUntil;
        if (m.Groups["recipient"].Success) return HandoverTemplateTags.RecipientName;
        if (m.Groups["technician"].Success) return HandoverTemplateTags.TechnicianName;
        if (m.Groups["name"].Success || m.Groups["party"].Success)
        {
            return party switch
            {
                Party.Technician => HandoverTemplateTags.TechnicianName,
                Party.Recipient => HandoverTemplateTags.RecipientName,
                _ => null,
            };
        }

        if (m.Groups["title"].Success)
        {
            return party switch
            {
                Party.Technician => HandoverTemplateTags.TechnicianTitle,
                Party.Recipient => HandoverTemplateTags.RecipientTitle,
                _ => null,
            };
        }

        if (m.Groups["department"].Success) return HandoverTemplateTags.Department;
        if (m.Groups["reason"].Success) return HandoverTemplateTags.ReturnReason;
        if (m.Groups["device"].Success) return HandoverTemplateTags.DeviceName;
        if (m.Groups["serial"].Success) return HandoverTemplateTags.DeviceSerial;
        if (m.Groups["asset"].Success) return HandoverTemplateTags.AssetTag;

        // Text the organization printed on purpose (its own name or address) stays as it is.
        if (!blank) return null;
        if (m.Groups["location"].Success) return HandoverTemplateTags.DeliveryLocation;
        if (m.Groups["organization"].Success) return HandoverTemplateTags.Organization;
        return m.Groups["notes"].Success ? HandoverTemplateTags.Notes : null;
    }

    private static Party ResolveParty(string marker, bool isReturnForm) => marker switch
    {
        "TESLIM ALAN" or "RECEIVED BY" => isReturnForm ? Party.Technician : Party.Recipient,
        "IADE EDEN" or "RETURNED BY" => Party.Recipient,
        _ when marker.StartsWith("PERSONEL", StringComparison.Ordinal) => Party.Recipient,
        _ when marker.StartsWith("ONAY", StringComparison.Ordinal) || marker == "APPROVED BY" => Party.Approver,
        _ => Party.Technician,
    };

    /// <summary>In "Unvanı: … Teslim Alanın Adı Soyadı:" the first value ends where the party name starts.</summary>
    private static int PartyStart(List<(int Index, Party Party)> parties, int nextLabel, int from)
    {
        foreach ((int index, _) in parties)
        {
            if (index >= from && index < nextLabel) return index;
        }

        return nextLabel;
    }

    private static bool TagItemsTable(XDocument doc, SortedSet<string> tags)
    {
        foreach (XElement header in doc.Descendants(W + "tr").ToList())
        {
            List<XElement> cells = header.Elements(W + "tc").ToList();
            string?[] columns = cells.Select(c => ColumnTag(Fold(CellText(c)).Trim())).ToArray();
            if (cells.Count < 2 || !columns.Contains(HandoverTemplateTags.ItemName) || columns.Count(c => c is not null) < 2) continue;

            // Rows that may still hold someone's equipment are emptied, so an old filled form can be reused safely.
            List<XElement> rows = header.ElementsAfterSelf(W + "tr")
                .TakeWhile(r => r.Elements(W + "tc").Count() == cells.Count && !StartsWithLabel(r)).ToList();
            if (rows.Count == 0) continue;
            foreach (XElement cell in rows.SelectMany(r => r.Elements(W + "tc"))) SetCellText(cell, string.Empty, null);

            bool hasSerialColumn = columns.Contains(HandoverTemplateTags.ItemSerial);
            List<XElement> first = rows[0].Elements(W + "tc").ToList();
            for (int i = 0; i < first.Count; i++)
            {
                string? tag = columns[i] == HandoverTemplateTags.ItemName && hasSerialColumn ? HandoverTemplateTags.ItemDescription : columns[i];
                string text = (i == 0 ? "{{#Items}}" : string.Empty) + (tag is null ? string.Empty : "{{" + tag + "}}") +
                              (i == first.Count - 1 ? "{{/Items}}" : string.Empty);
                if (text.Length > 0) SetCellText(first[i], text, null);
                if (tag is not null) tags.Add(tag);
            }

            tags.Add(HandoverTemplateTags.ItemsStart);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Signature and note rows below the equipment often share its columns; they start with their label. Without a colon
    /// only words that cannot be equipment count, because "Telefon" may be a phone that was handed over.
    /// </summary>
    private static bool StartsWithLabel(XElement row)
    {
        string first = row.Elements(W + "tc").Select(c => Fold(CellText(c)).Trim()).FirstOrDefault(t => t.Length > 0) ?? string.Empty;
        return first is "NOT" or "NOTLAR" or "ACIKLAMA" or "ACIKLAMALAR" or "NOTES" or "ONAY" || IsLabel(first);
    }

    private static bool IsLabel(string folded) =>
        folded.StartsWith("IMZA", StringComparison.Ordinal) || folded.StartsWith("SIGNATURE", StringComparison.Ordinal) ||
        PartyRegex().Match(folded) is { Success: true, Index: 0 } || LabelRegex().Match(folded) is { Success: true, Index: 0 };

    private static string? ColumnTag(string header)
    {
        if (header.Length is 0 or > 60) return null;
        bool Has(params string[] words) => words.Any(w => header.Contains(w, StringComparison.Ordinal));
        if (Has("SOYAD", "IMZA", "SIGNATURE")) return null;
        if (Has("SERI", "SERIAL", "S/N")) return HandoverTemplateTags.ItemSerial;
        if (Has("DEMIRBAS", "ASSET")) return HandoverTemplateTags.ItemAssetTag;
        if (Has("SIRA") || header is "NO" or "NO." or "#" or "S.NO" or "S. NO") return HandoverTemplateTags.ItemNo;
        if (Has("KONUM", "FOTOGRAF", "PHOTO", "SORUMLULUK")) return null;
        if (Has("HASAR", "KUSUR", "DAMAGE", "DEFECT")) return HandoverTemplateTags.ItemConditionNote;
        if (Has("MIKTAR", "ADET", "QTY", "QUANTITY")) return HandoverTemplateTags.ItemQuantity;
        if (Has("DURUM", "CONDITION")) return HandoverTemplateTags.ItemCondition;
        if (Has("CINS", "TURU", "TIPI", "KATEGORI", "CATEGORY") || header is "TUR" or "TIP" or "TYPE") return HandoverTemplateTags.ItemType;
        if (Has("EKIPMAN", "CIHAZ", "URUN", "MALZEME", "EQUIPMENT", "DESCRIPTION", "ITEM", "DEVICE")) return HandoverTemplateTags.ItemName;
        if (Has("MARKA", "MANUFACTURER", "BRAND")) return HandoverTemplateTags.ItemManufacturer;
        return Has("MODEL") ? HandoverTemplateTags.ItemModel : null;
    }

    /// <summary>
    /// The next cell, when it is empty or holds a short value. A filled form can be used as a template, and the name of
    /// the earlier holder must not stay on it. Another label (with or without colon) or a sentence is not a value.
    /// </summary>
    private static XElement? ValueCellToTheRight(XElement p, Match label)
    {
        XElement? cell = p.Ancestors(W + "tc").FirstOrDefault();
        XElement? next = cell?.ElementsAfterSelf(W + "tc").FirstOrDefault();
        if (next is null) return null;
        string text = Fold(CellText(next)).Trim();
        if (IsBlank(text)) return next;
        if (text.Length > MaxOldValue) return null;

        // The earlier holder's title can be a word that names a party elsewhere, and serial numbers are often written "S/N: …".
        if (label.Groups["title"].Success && !text.Contains(':') && (text.StartsWith("IT SORUMLUSU", StringComparison.Ordinal) || text.StartsWith("TEKNISYEN", StringComparison.Ordinal))) return next;
        if (label.Groups["serial"].Success && (text.StartsWith("S/N", StringComparison.Ordinal) || text.StartsWith("SN:", StringComparison.Ordinal))) return next;
        return !text.Contains(':') && !IsLabel(text) && !IsLabel(text + ":") ? next : null;
    }

    /// <summary>
    /// Forms often show both parties next to each other: "Teslim Eden | Teslim Alan" in one row and "Adı Soyadı:" twice in
    /// the next one. Remembers per table which columns belong to whom.
    /// </summary>
    private sealed class PartyColumns(bool isReturnForm)
    {
        private readonly Dictionary<XElement, List<(int Column, Party Party)>> _tables = [];
        private readonly HashSet<XElement> _rows = [];

        public Party? Find(XElement p)
        {
            XElement? cell = p.Ancestors(W + "tc").FirstOrDefault();
            XElement? row = cell?.Ancestors(W + "tr").FirstOrDefault();
            XElement? table = row?.Ancestors(W + "tbl").FirstOrDefault();
            if (cell is null || row is null || table is null) return null;
            if (_rows.Add(row)) ReadRow(table, row);
            if (!_tables.TryGetValue(table, out List<(int Column, Party Party)>? columns)) return null;

            int column = Cells(row).First(c => c.Cell == cell).Column;
            return columns.Where(c => c.Column <= column).Select(c => (Party?)c.Party).LastOrDefault();
        }

        private void ReadRow(XElement table, XElement row)
        {
            var found = new List<(int Column, Party Party)>();
            string before = string.Empty;
            foreach ((XElement cell, int column) in Cells(row))
            {
                string text = Fold(CellText(cell)).Trim();

                // The cell after "Unvanı:" holds a value, even when it reads "Teknisyen".
                if (!before.EndsWith(':') && PartyRegex().Match(text) is { Success: true, Index: 0 } m) found.Add((column, ResolveParty(m.Value, isReturnForm)));
                before = text;
            }

            if (found.Select(f => f.Party).Distinct().Count() > 1) _tables[table] = found;
            else if (found.Count > 0) _tables.Remove(table);
        }

        private static IEnumerable<(XElement Cell, int Column)> Cells(XElement row)
        {
            int column = 0;
            foreach (XElement cell in row.Descendants(W + "tc").Where(c => c.Ancestors(W + "tr").First() == row))
            {
                yield return (cell, column);
                string? span = (string?)cell.Element(W + "tcPr")?.Element(W + "gridSpan")?.Attribute(W + "val");
                column += int.TryParse(span, NumberStyles.Integer, CultureInfo.InvariantCulture, out int width) && width is > 1 and < 100 ? width : 1;
            }
        }
    }

    private static string CellText(XElement cell) => string.Concat(cell.Descendants(W + "t").Select(t => t.Value));

    private static void SetCellText(XElement cell, string text, XElement? formatFrom)
    {
        List<XElement> existing = cell.Descendants(W + "t").ToList();
        if (existing.Count > 0)
        {
            existing[0].Value = text;
            existing[0].SetAttributeValue(XNamespace.Xml + "space", "preserve");
            foreach (XElement t in existing.Skip(1)) t.Value = string.Empty;
            return;
        }

        if (text.Length == 0) return;
        XElement? p = cell.Element(W + "p");
        if (p is null)
        {
            p = new XElement(W + "p");
            cell.Add(p);
        }

        XElement? format = p.Element(W + "pPr")?.Element(W + "rPr") ?? formatFrom?.Elements(W + "r").FirstOrDefault()?.Element(W + "rPr");
        p.Add(new XElement(W + "r",
            format is null ? null : new XElement(W + "rPr", format.Elements().Where(e => e.Name != W + "b" && e.Name != W + "bCs" && e.Name != W + "ins" && e.Name != W + "del")),
            new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text)));
    }

    /// <summary>Replaces characters [start, end) of the paragraph text; an empty range inserts after the previous character.</summary>
    private static void ReplaceRange(List<XElement> texts, int start, int end, string replacement)
    {
        int position = 0;
        bool inserted = false;
        foreach (XElement t in texts)
        {
            string value = t.Value;
            int next = position + value.Length;
            bool touches = start == end ? !inserted && start > position && start <= next : position < end && next > start;
            if (touches)
            {
                int from = Math.Max(start - position, 0);
                int to = Math.Max(from, Math.Min(end - position, value.Length));
                t.Value = value[..from] + (inserted ? string.Empty : replacement) + value[to..];
                t.SetAttributeValue(XNamespace.Xml + "space", "preserve");
                inserted = true;
            }

            position = next;
        }
    }

    private static bool IsBlank(string value) => value.All(c => char.IsWhiteSpace(c) || c is '_' or '.' or '…' or '-' or '–' or '/');

    /// <summary>Upper case with Turkish letters mapped to ASCII. One character stays one character, so positions match.</summary>
    internal static string Fold(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (char c in value)
        {
            char u = char.ToUpper(c, Turkish);
            sb.Append(u switch
            {
                'İ' => 'I', 'Ş' => 'S', 'Ğ' => 'G', 'Ü' => 'U', 'Ö' => 'O', 'Ç' => 'C', '\u00A0' => ' ', _ => u,
            });
        }

        return sb.ToString();
    }
}
