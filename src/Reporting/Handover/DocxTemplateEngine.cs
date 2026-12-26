using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using ITDeviceReporting.Core.Handover;

namespace ITDeviceReporting.Reporting.Handover;

/// <summary>
/// Result of checking a handover template. Error and warning texts are stable codes ("UnknownTag:Foo") that the
/// UI localizes; nothing here is shown raw to end users.
/// </summary>
public sealed class DocxTemplateValidationResult
{
    public bool IsValid => Errors.Count == 0;
    public List<string> Errors { get; } = [];
    public List<string> Warnings { get; } = [];
    public SortedSet<string> FoundTags { get; } = new(StringComparer.Ordinal);
    public SortedSet<string> UnknownTags { get; } = new(StringComparer.Ordinal);
    public bool HasItemsBlock { get; set; }
}

/// <summary>
/// Fills {{Tag}} placeholders in an organization's own .docx handover form. Pure OpenXML via System.IO.Compression
/// and LINQ to XML, no third-party dependency. Word often splits one typed tag over several runs; tags are matched on
/// the paragraph's combined text and only the characters of the tag are replaced, so surrounding formatting stays.
/// A table row containing {{#Items}} … {{/Items}} is repeated once per equipment line; the same number of empty rows
/// that follow it are removed so the form keeps its page layout.
/// </summary>
public static partial class DocxTemplateEngine
{
    public const long MaxTemplateBytes = 10 * 1024 * 1024;
    private const int MaxEntries = 2000;
    private const long MaxEntryBytes = 50L * 1024 * 1024;
    private const long MaxTotalBytes = 200L * 1024 * 1024;

    /// <summary>Real forms stay far below this; deeper XML would overflow the stack while rows are copied.</summary>
    private const int MaxXmlDepth = 256;

    private const string StrictNamespace = "http://purl.oclc.org/ooxml/";
    private const string SettingsPart = "word/settings.xml";
    private const string SettingsRelationships = "word/_rels/settings.xml.rels";

    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XName P = W + "p";
    private static readonly XName T = W + "t";
    private static readonly XName Tr = W + "tr";
    private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XName Relationship = XName.Get("Relationship", "http://schemas.openxmlformats.org/package/2006/relationships");

    // A DDE field makes Word start another program; a LINK field loads data from another file.
    [GeneratedRegex(@"^\s*(DDE(AUTO)?|LINK)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UnsafeFieldRegex();

    // These fields read a picture, a document or a database from elsewhere when Word updates them.
    [GeneratedRegex(@"^\s*(INCLUDE(PICTURE|TEXT)?|IMPORT|DATABASE)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ExternalFieldRegex();

    // Anything between {{ and }} is treated as a tag, so a mistyped or re-cased tag is reported instead of silently
    // staying on the form.
    [GeneratedRegex(@"\{\{([^{}]{1,80}?)\}\}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TagRegex();

    private static readonly Dictionary<string, string> CanonicalTags = BuildCanonicalTags();

    private static Dictionary<string, string> BuildCanonicalTags()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string tag in HandoverTemplateTags.Fields.Concat(HandoverTemplateTags.ItemFields)
                     .Append(HandoverTemplateTags.ItemsStart).Append(HandoverTemplateTags.ItemsEnd))
        {
            map[tag] = tag;
        }

        return map;
    }

    /// <summary>
    /// Maps what is written in the document to a known tag name. Case does not matter, and Turkish dotted/dotless I
    /// (Word turns "{{DeliveryLocation}}" into "{{DELİVERYLOCATİON}}" on all-caps lines) is folded to I/i.
    /// Returns the trimmed raw text when the tag is unknown.
    /// </summary>
    public static string Canonicalize(string raw, out bool known)
    {
        ArgumentNullException.ThrowIfNull(raw);
        string folded = raw.Trim().Replace('\u0130', 'I').Replace('\u0131', 'i');
        known = CanonicalTags.TryGetValue(folded, out string? canonical);
        return known ? canonical! : raw.Trim();
    }

    public static DocxTemplateValidationResult Validate(string templatePath)
    {
        var result = new DocxTemplateValidationResult();
        var info = new FileInfo(templatePath);
        if (!info.Exists)
        {
            result.Errors.Add("NotFound");
            return result;
        }

        if (info.Length > MaxTemplateBytes)
        {
            result.Errors.Add("TooLarge");
            return result;
        }

        return Validate(File.ReadAllBytes(templatePath), info.Name);
    }

    public static DocxTemplateValidationResult Validate(byte[] templateBytes, string fileName)
    {
        ArgumentNullException.ThrowIfNull(templateBytes);
        var result = new DocxTemplateValidationResult();

        if (!string.Equals(Path.GetExtension(fileName), ".docx", StringComparison.OrdinalIgnoreCase))
        {
            result.Errors.Add(string.Equals(Path.GetExtension(fileName), ".docm", StringComparison.OrdinalIgnoreCase) ? "MacroEnabled" : "NotDocx");
            return result;
        }

        if (templateBytes.LongLength > MaxTemplateBytes)
        {
            result.Errors.Add("TooLarge");
            return result;
        }

        Dictionary<string, XDocument> parts;
        try
        {
            parts = ReadParts(templateBytes, result);
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException or IOException)
        {
            result.Errors.Add("NotDocx");
            return result;
        }

        if (!result.IsValid) return result;

        foreach (XDocument doc in parts.Values)
        {
            foreach (XElement p in doc.Descendants(P))
            {
                string text = ParagraphText(p);
                foreach (Match m in TagRegex().Matches(text))
                {
                    string tag = Canonicalize(m.Groups[1].Value, out bool known);
                    result.FoundTags.Add(tag);
                    if (!known)
                    {
                        result.UnknownTags.Add(tag);
                        continue;
                    }

                    if (tag is HandoverTemplateTags.ItemsStart or HandoverTemplateTags.ItemsEnd)
                    {
                        continue;
                    }

                    if (HandoverTemplateTags.ItemFields.Contains(tag) && FindItemsRow(p) is null)
                    {
                        result.Errors.Add($"ItemTagOutsideBlock:{tag}");
                    }
                }

                if (ContainsTag(text, HandoverTemplateTags.ItemsStart))
                {
                    XElement? row = p.Ancestors(Tr).FirstOrDefault();
                    if (row is null)
                    {
                        result.Errors.Add("ItemsBlockOutsideTable");
                    }
                    else if (!ContainsTag(RowText(row), HandoverTemplateTags.ItemsEnd))
                    {
                        result.Errors.Add("ItemsBlockNotClosedInRow");
                    }
                    else
                    {
                        result.HasItemsBlock = true;
                    }
                }
            }
        }

        foreach (string unknown in result.UnknownTags)
        {
            result.Errors.Add($"UnknownTag:{unknown}");
        }

        if (result.FoundTags.Count == 0) result.Warnings.Add("NoTags");
        else if (!result.HasItemsBlock) result.Warnings.Add("NoItemsBlock");

        return result;
    }

    /// <summary>
    /// Returns a new .docx with the tags replaced. The template must have passed <see cref="Validate(byte[], string)"/>.
    /// </summary>
    public static byte[] Fill(
        byte[] templateBytes,
        IReadOnlyDictionary<string, string> values,
        IReadOnlyList<IReadOnlyDictionary<string, string>> items)
    {
        ArgumentNullException.ThrowIfNull(templateBytes);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(items);

        var check = new DocxTemplateValidationResult();
        Dictionary<string, XDocument> parts = ReadParts(templateBytes, check);
        if (!check.IsValid)
        {
            throw new InvalidDataException("Template is not a valid .docx: " + string.Join(", ", check.Errors));
        }

        foreach (XDocument doc in parts.Values)
        {
            ExpandItemRows(doc, values, items);
            foreach (XElement p in doc.Descendants(P).ToList())
            {
                ReplaceInParagraph(p, tag => values.TryGetValue(tag, out string? v) ? v : null);
            }
        }

        return WriteParts(templateBytes, parts);
    }

    /// <summary>Applies <paramref name="change"/> to the document, header and footer XML and returns the new package.</summary>
    internal static byte[] Rewrite(byte[] docx, Action<XDocument> change)
    {
        var check = new DocxTemplateValidationResult();
        Dictionary<string, XDocument> parts = ReadParts(docx, check);
        if (!check.IsValid) throw new HandoverTemplateException(check);
        foreach (XDocument doc in parts.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Value)) change(doc);
        return WriteParts(docx, parts);
    }

    private static byte[] WriteParts(byte[] templateBytes, Dictionary<string, XDocument> parts)
    {
        using var output = new MemoryStream();
        using (var source = new ZipArchive(new MemoryStream(templateBytes), ZipArchiveMode.Read))
        using (var target = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                ZipArchiveEntry copy = target.CreateEntry(entry.FullName, CompressionLevel.Optimal);
                using Stream dest = copy.Open();
                if (entry.FullName is SettingsPart or SettingsRelationships)
                {
                    using Stream settingsSource = entry.Open();
                    WriteWithoutTemplateLink(LoadSafe(settingsSource), dest);
                }
                else if (parts.TryGetValue(entry.FullName, out XDocument? changed))
                {
                    SaveXml(changed, dest);
                }
                else
                {
                    using Stream src = entry.Open();
                    src.CopyTo(dest);
                }
            }
        }

        return output.ToArray();
    }

    private static void SaveXml(XDocument doc, Stream dest)
    {
        using XmlWriter writer = XmlWriter.Create(dest, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = false });
        doc.Save(writer);
    }

    /// <summary>
    /// Forms made in Word often still point to the .dotx they came from. Word would contact that address each time the
    /// finished form is opened, so the link is left out. Nothing visible depends on it.
    /// </summary>
    private static void WriteWithoutTemplateLink(XDocument doc, Stream dest)
    {
        doc.Descendants(W + "attachedTemplate").Remove();
        doc.Descendants(Relationship).Where(IsTemplateLink).Remove();
        SaveXml(doc, dest);
    }

    private static readonly string[] ActiveRelationships =
        ["/oleObject", "/control", "/activeXControlBinary", "/aFChunk", "/vbaProject"];

    /// <summary>Elements that open their address only after a click.</summary>
    private static readonly string[] LinkElements = ["hyperlink", "hlinkClick", "hlinkHover", "hlinkMouseOver"];

    private static bool IsTemplateLink(XElement relationship) => HasType(relationship, "/attachedTemplate");

    private static bool HasType(XElement relationship, string ending) =>
        ((string?)relationship.Attribute("Type") ?? string.Empty).EndsWith(ending, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A form must be complete in itself: linked pictures, objects or data would be fetched from elsewhere when somebody
    /// opens it, and controls or DDE fields can start programs. Ordinary hyperlinks are fine, they wait for a click.
    /// </summary>
    private static string? FindUnsafeContent(ZipArchive zip)
    {
        foreach (ZipArchiveEntry e in zip.Entries)
        {
            if (e.FullName.StartsWith("word/activeX/", StringComparison.OrdinalIgnoreCase) ||
                (e.FullName.StartsWith("word/embeddings/", StringComparison.OrdinalIgnoreCase) && e.FullName.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)))
            {
                return "ActiveContent";
            }

            // The folder names above are only a convention; the relationship type decides what Word does with a part.
            if (!e.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)) continue;
            using Stream s = e.Open();
            List<XElement> relationships = LoadSafe(s).Descendants(Relationship).ToList();
            if (relationships.Any(r => ActiveRelationships.Any(type => HasType(r, type)))) return "ActiveContent";
            bool external = relationships.Any(r =>
                string.Equals((string?)r.Attribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase) &&
                !HasType(r, "/hyperlink") &&
                !(IsTemplateLink(r) && e.FullName == SettingsRelationships));
            if (external) return "ExternalContent";
        }

        return null;
    }

    /// <summary>
    /// Embedded objects can be stored like ordinary files, so the element is checked too. A picture that borrows the
    /// address of a hyperlink would be fetched without a click.
    /// </summary>
    private static string? FindUnsafeElement(ZipArchive zip, string partName, XDocument doc)
    {
        if (doc.Descendants().Any(e => e.Name.LocalName == "OLEObject")) return "ActiveContent";

        int slash = partName.LastIndexOf('/') + 1;
        string relsName = $"{partName[..slash]}_rels/{partName[slash..]}.rels";
        ZipArchiveEntry? rels = zip.Entries.FirstOrDefault(e => e.FullName.Equals(relsName, StringComparison.OrdinalIgnoreCase));
        if (rels is null) return null;
        using Stream s = rels.Open();
        HashSet<string> links = LoadSafe(s).Descendants(Relationship)
            .Where(r => HasType(r, "/hyperlink"))
            .Select(r => (string?)r.Attribute("Id") ?? string.Empty)
            .ToHashSet(StringComparer.Ordinal);
        bool borrowed = links.Count > 0 && doc.Descendants().Any(e =>
            !LinkElements.Contains(e.Name.LocalName) && e.Attributes().Any(a => a.Name.Namespace == R && links.Contains(a.Value)));
        return borrowed ? "ExternalContent" : null;
    }

    /// <summary>
    /// Reads field instructions the way Word does: from "begin" to "separate" or "end", also over several runs and
    /// paragraphs. A field whose name comes from another field is refused as well, because its name cannot be checked.
    /// Text deleted with Track Changes is read once with and once without the deletion, since both can become the field.
    /// Returns the error code, or null when every field is harmless.
    /// </summary>
    private static string? FindUnsafeField(XDocument doc)
    {
        string? problem = null;
        foreach (string instruction in FieldInstructions(doc))
        {
            if (UnsafeFieldRegex().IsMatch(instruction)) return "ActiveContent";
            if (ExternalFieldRegex().IsMatch(instruction)) problem = "ExternalContent";
        }

        return problem;
    }

    private static IEnumerable<string> FieldInstructions(XDocument doc)
    {
        const string unknownName = "DDE"; // a name that cannot be read is treated like the worst one
        var open = new Stack<FieldText?>(); // null: the instruction is complete, the field result follows
        foreach (XElement e in doc.Descendants())
        {
            if (e.Name == W + "fldSimple")
            {
                yield return (string?)e.Attribute(W + "instr") ?? string.Empty;
            }
            else if (e.Name == W + "instrText" || e.Name == W + "delInstrText")
            {
                if (open.TryPeek(out FieldText? instruction)) instruction?.Append(e.Value, deleted: e.Name == W + "delInstrText");
                else yield return e.Value;
            }
            else if (e.Name == W + "fldChar")
            {
                string? type = (string?)e.Attribute(W + "fldCharType");
                if (type == "begin")
                {
                    if (open.TryPeek(out FieldText? outer) && outer is { NameIsOpen: true }) yield return unknownName;
                    open.Push(new FieldText());
                }
                else if (open.TryPop(out FieldText? finished))
                {
                    foreach (string text in finished?.Readings ?? []) yield return text;
                    if (type == "separate") open.Push(null);
                }
            }
        }

        foreach (FieldText? rest in open)
        {
            foreach (string text in rest?.Readings ?? []) yield return text;
        }
    }

    /// <summary>The instruction of one field, with and without the text deleted by Track Changes.</summary>
    private sealed class FieldText
    {
        private readonly StringBuilder _all = new();
        private readonly StringBuilder _kept = new();

        public string[] Readings => [_all.ToString(), _kept.ToString()];

        /// <summary>True while more letters could still belong to the field name.</summary>
        public bool NameIsOpen => IsOpen(_all.ToString()) || (_kept.Length > 0 && IsOpen(_kept.ToString()));

        public void Append(string text, bool deleted)
        {
            _all.Append(text);
            if (!deleted) _kept.Append(text);
        }

        private static bool IsOpen(string text) => text.TrimStart().All(char.IsAsciiLetter);
    }

    private static Dictionary<string, XDocument> ReadParts(byte[] bytes, DocxTemplateValidationResult result)
    {
        var parts = new Dictionary<string, XDocument>(StringComparer.Ordinal);
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);

        if (zip.Entries.Count > MaxEntries)
        {
            result.Errors.Add("TooManyEntries");
            return parts;
        }

        long total = 0;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ZipArchiveEntry e in zip.Entries)
        {
            // Two parts with one name: the checks could look at one and Word open the other.
            if (!names.Add(e.FullName))
            {
                result.Errors.Add("NotDocx");
                return parts;
            }

            total += e.Length;
            if (e.Length > MaxEntryBytes || total > MaxTotalBytes)
            {
                result.Errors.Add("TooLarge");
                return parts;
            }

            if (e.FullName.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase))
            {
                result.Errors.Add("MacroEnabled");
                return parts;
            }
        }

        ZipArchiveEntry? contentTypes = zip.Entries.FirstOrDefault(e => e.FullName.Equals("[Content_Types].xml", StringComparison.OrdinalIgnoreCase));
        if (contentTypes is not null)
        {
            using Stream types = contentTypes.Open();
            foreach (XElement e in LoadSafe(types).Descendants())
            {
                string type = (string?)e.Attribute("ContentType") ?? string.Empty;
                if (type.Contains("macroEnabled", StringComparison.OrdinalIgnoreCase))
                {
                    result.Errors.Add("MacroEnabled");
                    return parts;
                }

                // Word always names these parts .xml. Under another name the checks below would not look inside.
                string part = (string?)e.Attribute("PartName") ?? "." + (string?)e.Attribute("Extension");
                if (type.Contains("wordprocessingml", StringComparison.OrdinalIgnoreCase) && !part.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                {
                    result.Errors.Add("NotDocx");
                    return parts;
                }
            }
        }

        if (zip.GetEntry("word/document.xml") is null)
        {
            result.Errors.Add("MissingDocument");
            return parts;
        }

        if (FindUnsafeContent(zip) is { } problem)
        {
            result.Errors.Add(problem);
            return parts;
        }

        foreach (ZipArchiveEntry e in zip.Entries)
        {
            string name = e.FullName;
            bool isPart = name == "word/document.xml" ||
                (name.StartsWith("word/header", StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal)) ||
                (name.StartsWith("word/footer", StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal));
            if (!isPart && !name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) continue;

            // Footnotes, comments and other parts are not filled in, but their fields run as well.
            using Stream s = e.Open();
            XDocument doc = LoadSafe(s);

            // "Strict Open XML" uses other names for everything: no tag would be found and no field checked.
            if (doc.Root!.DescendantsAndSelf().Any(e => e.Name.NamespaceName.StartsWith(StrictNamespace, StringComparison.OrdinalIgnoreCase)))
            {
                result.Errors.Add("StrictFormat");
                return parts;
            }

            if (isPart) parts[name] = doc;
            if ((FindUnsafeElement(zip, name, doc) ?? FindUnsafeField(doc)) is { } fieldProblem)
            {
                result.Errors.Add(fieldProblem);
                return parts;
            }
        }

        return parts;
    }

    private static XDocument LoadSafe(Stream s)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersFromEntities = 0,
        };
        using var buffer = new MemoryStream();
        s.CopyTo(buffer);
        buffer.Position = 0;
        using (XmlReader probe = XmlReader.Create(buffer, settings))
        {
            while (probe.Read())
            {
                if (probe.Depth > MaxXmlDepth) throw new XmlException("The document is nested too deeply.");
            }
        }

        buffer.Position = 0;
        using XmlReader reader = XmlReader.Create(buffer, settings);
        return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
    }

    private static void ExpandItemRows(
        XDocument doc,
        IReadOnlyDictionary<string, string> values,
        IReadOnlyList<IReadOnlyDictionary<string, string>> items)
    {
        // Only the row that holds the tag itself: many forms place their tables inside a larger layout table.
        List<XElement> templateRows = doc.Descendants(P)
            .Where(p => ContainsTag(ParagraphText(p), HandoverTemplateTags.ItemsStart))
            .Select(p => p.Ancestors(Tr).FirstOrDefault())
            .OfType<XElement>()
            .Distinct()
            .ToList();

        foreach (XElement row in templateRows)
        {
            if (items.Count == 0)
            {
                foreach (XElement p in row.Descendants(P).ToList())
                {
                    ReplaceInParagraph(p, _ => string.Empty);
                }

                continue;
            }

            var clones = new List<XElement>(items.Count);
            foreach (IReadOnlyDictionary<string, string> item in items)
            {
                var clone = new XElement(row);
                foreach (XElement p in clone.Descendants(P).ToList())
                {
                    ReplaceInParagraph(p, tag =>
                        tag is HandoverTemplateTags.ItemsStart or HandoverTemplateTags.ItemsEnd ? string.Empty
                        : item.TryGetValue(tag, out string? v) ? v
                        : values.TryGetValue(tag, out string? g) ? g
                        : null);
                }

                clones.Add(clone);
            }

            MakeIdsUnique(doc, clones);
            row.AddAfterSelf(clones);
            row.Remove();

            // Keep the table height: drop as many following empty rows as rows were added.
            XElement last = clones[^1];
            int toRemove = items.Count - 1;
            while (toRemove > 0 && last.ElementsAfterSelf().FirstOrDefault() is { } next && next.Name == Tr && IsEmptyRow(next))
            {
                next.Remove();
                toRemove--;
            }
        }
    }

    /// <summary>
    /// Bookmarks, content controls and pictures carry ids that may occur only once in a document. The first row keeps them.
    /// </summary>
    private static void MakeIdsUnique(XDocument doc, List<XElement> rows)
    {
        static bool IsPicture(XElement e) => e.Name.LocalName == "docPr";
        long next = doc.Descendants().Where(IsPicture)
            .Select(e => long.TryParse((string?)e.Attribute("id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long id) ? id : 0)
            .DefaultIfEmpty().Max();
        foreach (XElement row in rows.Skip(1))
        {
            row.Descendants().Where(e => e.Name == W + "bookmarkStart" || e.Name == W + "bookmarkEnd" ||
                (e.Name == W + "id" && e.Parent?.Name == W + "sdtPr")).Remove();
            row.DescendantsAndSelf().Attributes().Where(a => a.Name.LocalName is "paraId" or "textId").Remove();
            foreach (XElement picture in row.Descendants().Where(IsPicture)) picture.SetAttributeValue("id", ++next);
        }
    }

    private static void ReplaceInParagraph(XElement paragraph, Func<string, string?> resolve)
    {
        List<XElement> texts = OwnTexts(paragraph);
        if (texts.Count == 0) return;

        string full = string.Concat(texts.Select(t => t.Value));
        if (!full.Contains("{{", StringComparison.Ordinal)) return;

        MatchCollection matches = TagRegex().Matches(full);
        for (int mi = matches.Count - 1; mi >= 0; mi--)
        {
            Match m = matches[mi];
            string tag = Canonicalize(m.Groups[1].Value, out bool known);
            if (!known) continue;
            string? replacement = resolve(tag);
            if (replacement is null) continue;
            Splice(texts, m.Index, m.Index + m.Length, CleanValue(replacement));
        }
    }

    private static void Splice(List<XElement> texts, int start, int end, string replacement)
    {
        int segStart = 0;
        bool inserted = false;
        foreach (XElement t in texts)
        {
            string value = t.Value;
            int segEnd = segStart + value.Length;
            if (segStart < end && segEnd > start)
            {
                int localS = Math.Max(start - segStart, 0);
                int localE = Math.Min(end - segStart, value.Length);
                string updated = value[..localS] + (inserted ? string.Empty : replacement) + value[localE..];
                inserted = true;
                t.Value = updated;
                t.SetAttributeValue(XNamespace.Xml + "space", "preserve");
            }

            segStart = segEnd;
        }
    }

    /// <summary>Text elements that belong to this paragraph (not to a nested text-box paragraph).</summary>
    internal static List<XElement> OwnTexts(XElement paragraph) =>
        paragraph.Descendants(T).Where(t => t.Ancestors(P).First() == paragraph).ToList();

    private static string ParagraphText(XElement paragraph) => string.Concat(OwnTexts(paragraph).Select(t => t.Value));

    private static string RowText(XElement row) => string.Concat(row.Descendants(T).Select(t => t.Value));

    private static bool IsEmptyRow(XElement row) =>
        string.IsNullOrWhiteSpace(RowText(row)) &&
        row.Descendants(W + "bookmarkStart").Count() == row.Descendants(W + "bookmarkEnd").Count() &&
        !row.Descendants().Any(e => e.Name == W + "drawing" || e.Name == W + "pict" || e.Name == W + "object" || e.Name == W + "sym");

    private static bool ContainsTag(string text, string tag) =>
        TagRegex().Matches(text).Any(m => Canonicalize(m.Groups[1].Value, out bool known) == tag && known);

    private static XElement? FindItemsRow(XElement paragraph)
    {
        XElement? row = paragraph.Ancestors(Tr).FirstOrDefault();
        return row is not null && ContainsTag(RowText(row), HandoverTemplateTags.ItemsStart) ? row : null;
    }

    /// <summary>Single line, no characters that are illegal in XML.</summary>
    private static string CleanValue(string value)
    {
        string single = value.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
        var sb = new StringBuilder(single.Length);
        for (int i = 0; i < single.Length; i++)
        {
            char ch = single[i];
            if (char.IsHighSurrogate(ch) && i + 1 < single.Length && char.IsLowSurrogate(single[i + 1]))
            {
                sb.Append(ch).Append(single[++i]);
            }
            else if (ch == '\t' || XmlConvert.IsXmlChar(ch))
            {
                sb.Append(ch);
            }
        }

        return sb.ToString();
    }
}
