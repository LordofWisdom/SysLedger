using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using ITDeviceReporting.Core.Handover;

namespace ITDeviceReporting.Reporting.Handover;

/// <summary>One item of the form checklist. <see cref="Key"/> is a localization key.</summary>
public sealed record HandoverCheckItem(string Key, bool Ok);

/// <summary>
/// Compares an organization's own template with what a traceable equipment handover needs: who, what, when, in which
/// condition, on which terms and with whose signatures. It informs; it never blocks a template.
/// </summary>
public static class HandoverStandardCheck
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    public static IReadOnlyList<HandoverCheckItem> Evaluate(byte[] template, string fileName)
    {
        DocxTemplateValidationResult v = DocxTemplateEngine.Validate(template, fileName);
        string text = v.IsValid ? HandoverTemplateAutoTagger.Fold(ReadText(template)) : string.Empty;
        bool Tag(params string[] names) => names.Any(v.FoundTags.Contains);
        bool Word(params string[] words) => words.Any(w => text.Contains(w, StringComparison.Ordinal));

        return
        [
            new("handover.check.formNo", Tag(HandoverTemplateTags.FormNo, HandoverTemplateTags.DeviceName, HandoverTemplateTags.FormReference)),
            new("handover.check.date", Tag(HandoverTemplateTags.FormDate)),
            new("handover.check.recipient", Tag(HandoverTemplateTags.RecipientName)),
            new("handover.check.department", Tag(HandoverTemplateTags.Department)),
            new("handover.check.technician", Tag(HandoverTemplateTags.TechnicianName)),
            new("handover.check.items", v.HasItemsBlock),
            new("handover.check.serial", Tag(HandoverTemplateTags.ItemSerial, HandoverTemplateTags.ItemName, HandoverTemplateTags.DeviceSerial)),
            new("handover.check.condition", Tag(HandoverTemplateTags.ItemCondition, HandoverTemplateTags.ItemConditionNote)),
            new("handover.check.terms", Word("TAAHHU", "KABUL EDER", "BEYAN EDER", "TESLIM ALDIM", "TAZMIN", "SORUMLU TUTUL", "YUKUMLULUK", "RESPONSIBLE", "I ACCEPT", "I AGREE", "UNDERTAKE", "ACKNOWLEDGE")),
            new("handover.check.signatures", Word("IMZA", "SIGNATURE")),
            new("handover.check.approval", Word("ONAY", "APPROV")),
        ];
    }

    private static string ReadText(byte[] docx)
    {
        using var zip = new ZipArchive(new MemoryStream(docx), ZipArchiveMode.Read);
        using Stream s = zip.GetEntry("word/document.xml")!.Open();
        using XmlReader reader = XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return string.Join('\n', XDocument.Load(reader).Descendants(W + "p").Select(p => string.Concat(p.Descendants(W + "t").Select(t => t.Value))));
    }
}
