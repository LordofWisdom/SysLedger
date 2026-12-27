using System.Globalization;
using System.Text;
using System.Text.Json;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.Core.Handover;

/// <summary>
/// Local handover register for analytics (Power BI, Excel, etc.).
/// Each form writes one immutable &lt;name&gt;.handover.json (the source of truth). handover_records.csv (one row per form)
/// and handover_items.csv (one row per equipment line, joined on RecordId) are always rebuilt from those files,
/// so a deleted or damaged CSV can be regenerated. CSV: UTF-8 with BOM, comma separated, invariant culture,
/// dates yyyy-MM-dd, timestamps ISO 8601. Columns are only ever appended, never renamed.
/// </summary>
public static class HandoverLedger
{
    public const string FolderName = "Handover";
    public const string RecordsCsvName = "handover_records.csv";
    public const string ItemsCsvName = "handover_items.csv";
    public const string RecordSuffix = ".handover.json";

    private const long MaxRecordBytes = 1024 * 1024;
    private const int MaxReadAttempts = 10;
    private static readonly TimeSpan ReadRetryDelay = TimeSpan.FromMilliseconds(50);

    public static readonly IReadOnlyList<string> RecordColumns =
    [
        "RecordId", "SchemaVersion", "FormType", "FormNo", "FormDate", "CreatedAt", "Organization", "DeliveryLocation",
        "Department", "RecipientName", "RecipientKey", "RecipientTitle", "TechnicianName", "TechnicianTitle",
        "TemporaryUntil", "ReturnReason", "RelatedRecordId", "Supersedes", "ReportId", "TemplateName", "TemplateSha256",
        "AppVersion", "ItemCount"
    ];

    public static readonly IReadOnlyList<string> ItemColumns =
    [
        "RecordId", "LineNo", "ItemType", "ItemName", "Manufacturer", "Model", "SerialNumber", "AssetTag", "Quantity",
        "Source", "Condition", "ConditionNote", "TypeLabel"
    ];

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private static readonly UTF8Encoding Utf8Bom = new(encoderShouldEmitUTF8Identifier: true);
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>"&lt;FormNo&gt;_&lt;yyyy-MM-dd&gt;_&lt;FormType&gt;", made unique inside the folder (also against existing .docx files).</summary>
    public static string BuildUniqueBaseName(string directory, HandoverRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        string stem = string.Join('_',
            PathSecurity.SanitizeFileSegment(record.FormNo, "DEVICE"),
            record.FormDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            record.FormType.ToString());

        string candidate = stem;
        for (int i = 2; Exists(directory, candidate); i++)
        {
            candidate = $"{stem}_{i.ToString(CultureInfo.InvariantCulture)}";
        }

        return candidate;
    }

    /// <summary>
    /// Writes the record once (never overwrites) and rebuilds both CSV files. Returns the JSON path.
    /// </summary>
    public static string SaveRecord(string directory, HandoverRecord record, string baseName) =>
        SaveRecord(directory, record, baseName, out _);

    /// <summary>
    /// As above. The JSON file is the record; a CSV that is open in Excel cannot be replaced, which is reported in
    /// <paramref name="csvUpdated"/> and repaired by the next form instead of failing a form that already exists.
    /// </summary>
    public static string SaveRecord(string directory, HandoverRecord record, string baseName, out bool csvUpdated)
    {
        ArgumentNullException.ThrowIfNull(record);
        Directory.CreateDirectory(directory);
        string path = PathSecurity.SafeCombine(directory, baseName + RecordSuffix);

        string json = JsonSerializer.Serialize(record, JsonOptions);
        PathSecurity.WriteNewFile(path, stream => stream.Write(Utf8NoBom.GetBytes(json)));

        try
        {
            Rebuild(directory);
            csvUpdated = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException)
        {
            csvUpdated = false;
        }

        return path;
    }

    /// <summary>Reads every record in the folder; unreadable files are reported in <paramref name="skipped"/>, not guessed.</summary>
    public static List<HandoverRecord> LoadRecords(string directory, ICollection<string>? skipped = null) =>
        LoadRecords(directory, skipped, out _);

    private static List<HandoverRecord> LoadRecords(string directory, ICollection<string>? skipped, out int inaccessible)
    {
        inaccessible = 0;
        var records = new List<HandoverRecord>();
        if (!Directory.Exists(directory)) return records;

        foreach (string file in Directory.EnumerateFiles(directory, "*" + RecordSuffix, SearchOption.TopDirectoryOnly))
        {
            try
            {
                if (new FileInfo(file).Length > MaxRecordBytes)
                {
                    skipped?.Add(Path.GetFileName(file));
                    continue;
                }

                HandoverRecord? r = JsonSerializer.Deserialize<HandoverRecord>(File.ReadAllText(file, Encoding.UTF8), JsonOptions);
                if (r is null || r.RecordId == Guid.Empty || r.Items is null || r.Items.Contains(null!))
                {
                    skipped?.Add(Path.GetFileName(file));
                    continue;
                }

                records.Add(r);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                if (ex is IOException or UnauthorizedAccessException) inaccessible++;
                skipped?.Add(Path.GetFileName(file));
            }
        }

        return records
            .OrderBy(r => r.CreatedAt)
            .ThenBy(r => r.RecordId)
            .ToList();
    }

    /// <summary>
    /// Regenerates handover_records.csv and handover_items.csv from the JSON records. A damaged record is left out, but a
    /// record that is only locked at the moment stops the rebuild: the old list is better than one that lost a form.
    /// Two running copies of the program take turns, otherwise the slower one could write a list without the newest form.
    /// </summary>
    public static void Rebuild(string directory, ICollection<string>? skipped = null)
    {
        Directory.CreateDirectory(directory);
        DirectoryLock.Run("Handover", directory, () =>
        {
            RebuildCore(directory, skipped);
            return true;
        });
    }

    private static void RebuildCore(string directory, ICollection<string>? skipped)
    {
        // Another copy may be writing its own record at this moment, which takes milliseconds.
        List<HandoverRecord> records;
        List<string> unread;
        int inaccessible;
        for (int attempt = 1; ; attempt++)
        {
            unread = [];
            records = LoadRecords(directory, unread, out inaccessible);
            if (inaccessible == 0 || attempt == MaxReadAttempts) break;
            Thread.Sleep(ReadRetryDelay);
        }

        foreach (string file in unread) skipped?.Add(file);
        if (inaccessible > 0) throw new IOException($"{inaccessible} handover record(s) cannot be read at the moment; the register was not changed.");
        PathSecurity.AtomicWriteAllText(PathSecurity.SafeCombine(directory, RecordsCsvName), BuildRecordsCsv(records), Utf8Bom);
        PathSecurity.AtomicWriteAllText(PathSecurity.SafeCombine(directory, ItemsCsvName), BuildItemsCsv(records), Utf8Bom);
    }

    public static string BuildRecordsCsv(IEnumerable<HandoverRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var sb = new StringBuilder();
        AppendRow(sb, RecordColumns);
        foreach (HandoverRecord r in records)
        {
            AppendRow(sb,
            [
                r.RecordId.ToString("D"),
                r.SchemaVersion.ToString(CultureInfo.InvariantCulture),
                r.FormType.ToString(),
                r.FormNo,
                Date(r.FormDate),
                r.CreatedAt.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture),
                r.Organization,
                r.DeliveryLocation,
                r.Department,
                r.RecipientName,
                r.RecipientKey,
                r.RecipientTitle,
                r.TechnicianName,
                r.TechnicianTitle,
                r.TemporaryUntil is { } until ? Date(until) : string.Empty,
                r.ReturnReason == HandoverReturnReason.None ? string.Empty : r.ReturnReason.ToString(),
                r.RelatedRecordId?.ToString("D") ?? string.Empty,
                r.Supersedes?.ToString("D") ?? string.Empty,
                r.ReportId,
                r.TemplateName,
                r.TemplateSha256,
                r.AppVersion,
                r.Items.Count.ToString(CultureInfo.InvariantCulture),
            ]);
        }

        return sb.ToString();
    }

    public static string BuildItemsCsv(IEnumerable<HandoverRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var sb = new StringBuilder();
        AppendRow(sb, ItemColumns);
        foreach (HandoverRecord r in records)
        {
            foreach (HandoverItem i in r.Items)
            {
                AppendRow(sb,
                [
                    r.RecordId.ToString("D"),
                    i.LineNo.ToString(CultureInfo.InvariantCulture),
                    i.ItemType.ToString(),
                    i.ItemName,
                    i.Manufacturer,
                    i.Model,
                    i.SerialNumber,
                    i.AssetTag,
                    i.Quantity.ToString(CultureInfo.InvariantCulture),
                    i.Source.ToString(),
                    i.Condition == HandoverItemCondition.Unspecified ? string.Empty : i.Condition.ToString(),
                    i.ConditionNote,
                    i.TypeLabel,
                ]);
            }
        }

        return sb.ToString();
    }

    private static bool Exists(string directory, string baseName) =>
        File.Exists(Path.Combine(directory, baseName + RecordSuffix)) ||
        File.Exists(Path.Combine(directory, baseName + ".docx"));

    private static string Date(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static void AppendRow(StringBuilder sb, IEnumerable<string> values)
    {
        sb.Append(string.Join(',', values.Select(SafeTextEncoder.CsvEscape)));
        sb.Append("\r\n");
    }
}
