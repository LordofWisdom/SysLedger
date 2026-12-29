using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.App.ViewModels;

/// <summary>One of the three reports to choose from.</summary>
public sealed class ModeChoice(ReportMode mode, string icon, Action<ModeChoice> chosen) : Observable
{
    private bool _isChosen;

    public ReportMode Mode { get; } = mode;
    public string Icon { get; } = icon;
    public string Title { get; private set; } = string.Empty;
    public string Hint { get; private set; } = string.Empty;
    public string Badge { get; private set; } = string.Empty;
    public IReadOnlyList<string> Contents { get; private set; } = [];
    public string Key => Mode.ToString();

    public bool IsChosen
    {
        get => _isChosen;
        set
        {
            if (Set(ref _isChosen, value) && value) chosen(this);
        }
    }

    internal void Translate(ILocalizer loc)
    {
        string key = Mode switch { ReportMode.OnePageSummary => "onePage", ReportMode.Advanced => "advanced", _ => "standard" };
        Title = loc.Get($"home.choice.{key}");
        Hint = loc.Get($"mode.{key}.desc");
        Badge = Mode == ReportMode.Standard ? loc.Get("home.choice.recommended") : string.Empty;
        Contents = loc.Get($"mode.{key}.bullets").Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim().TrimStart('•', '-', ' ').Trim()).Where(line => line.Length > 0).ToList();
        Changed(string.Empty);
    }
}

/// <summary>Something that can be added to a report.</summary>
public sealed class OptionItem(string key, string icon, string titleKey, string hintKey, Func<bool> read, Action<bool> write) : Observable
{
    public string Key { get; } = key;
    public string Icon { get; } = icon;
    public string Title { get; private set; } = string.Empty;
    public string Hint { get; private set; } = string.Empty;
    public string State { get; private set; } = string.Empty;
    private ILocalizer? _loc;

    public bool IsOn
    {
        get => read();
        set
        {
            if (read() == value) return;
            write(value);
            Refresh();
        }
    }

    internal void Translate(ILocalizer loc)
    {
        _loc = loc;
        Title = loc.Get(titleKey);
        Hint = loc.Get(hintKey);
        Refresh();
    }

    internal void Refresh()
    {
        State = _loc?.Get(IsOn ? "main.on" : "main.off") ?? string.Empty;
        Changed(string.Empty);
    }
}

/// <summary>A kind of report the list can be limited to.</summary>
public sealed class FilterChoice(ReportMode? mode, string icon, string title, int count, bool isChosen, Action<FilterChoice> chosen) : Observable
{
    private bool _isChosen = isChosen;

    public ReportMode? Mode { get; } = mode;
    public string Icon { get; } = icon;
    public string Title { get; } = title;
    public int Count { get; } = count;
    public string CountText { get; } = count.ToString(CultureInfo.InvariantCulture);

    public bool IsChosen
    {
        get => _isChosen;
        set
        {
            if (Set(ref _isChosen, value) && value) chosen(this);
        }
    }
}

/// <summary>One saved report in a list.</summary>
public sealed partial class ReportItem : Observable
{
    private readonly Action _checkedChanged;
    private bool _isChecked;

    public ReportItem(ReportArchiveEntry entry, ILocalizer loc, DateTime today, bool isChecked, Action checkedChanged)
    {
        CultureInfo culture = CultureInfo.GetCultureInfo(loc.LanguageCode);
        Entry = entry;
        _isChecked = isChecked;
        _checkedChanged = checkedChanged;
        ReportArchiveStatus status = entry.ResolveStatus();
        DateTime created = entry.CreatedAt.LocalDateTime;
        (Icon, ModeText) = entry.Mode switch
        {
            ReportMode.OnePageSummary => ("page", loc.Get("center.mode.onePage")),
            ReportMode.Advanced => ("pulse", loc.Get("center.mode.advanced")),
            _ => ("docs", loc.Get("center.mode.standard")),
        };
        DateText = created.ToString("g", culture);
        DayText = created.ToString("d MMMM yyyy", culture);
        TimeText = created.ToString("t", culture);
        int days = (today.Date - created.Date).Days;
        DayGroup = loc.Get(days switch { <= 0 => "main.day.today", 1 => "main.day.yesterday", < 7 => "main.day.week", < 31 => "main.day.month", _ => "main.day.older" });
        HasProblem = status != ReportArchiveStatus.Available;
        ProblemText = HasProblem ? loc.Get(status == ReportArchiveStatus.Partial ? "center.status.partial" : "center.status.missing") : string.Empty;
        ScoreText = entry.HealthScore?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        ScoreLine = entry.HealthScore is int score ? loc.Format("main.scoreOf", score) : string.Empty;
        AccessibleName = $"{entry.DisplayName}, {ModeText}, {DateText}" + (HasProblem ? $", {ProblemText}" : string.Empty);
        CheckName = loc.Format("main.select", entry.DisplayName);
    }

    public ReportArchiveEntry Entry { get; }
    public string Name => Entry.DisplayName;

    /// <summary>The name a person gave the report, otherwise the computer: the file name repeats kind and date.</summary>
    public string Title => Entry.ComputerName.Length > 0 && FileName().IsMatch(Entry.DisplayName) ? Entry.ComputerName : Entry.DisplayName;

    /// <summary>Kind and date in one line.</summary>
    public string Line => $"{ModeText}, {DateText}";

    public string Device => Entry.ComputerName;
    public string Icon { get; }
    public string ModeText { get; }
    public string DateText { get; }
    public string DayText { get; }
    public string TimeText { get; }
    public string DayGroup { get; }
    public string FormatsText => Entry.FormatSummary;
    public bool HasProblem { get; }
    public string ProblemText { get; }
    public int? Score => Entry.HealthScore;
    public string ScoreText { get; }
    public string ScoreLine { get; }
    public string AccessibleName { get; }
    public string CheckName { get; }
    public string Location => Entry.PdfPath.Length > 0 ? Entry.PdfPath : Entry.HtmlPath.Length > 0 ? Entry.HtmlPath : Entry.OutputDirectory;

    // Buttons ask after every click whether they are possible, and the folder can be on a server. The list is read again
    // with F5, and opening a file checks it once more.
    private bool? _hasPdf, _hasHtml, _hasJson;

    public bool HasPdf => _hasPdf ??= File.Exists(Entry.PdfPath);
    public bool HasHtml => _hasHtml ??= File.Exists(Entry.HtmlPath);
    public bool HasJson => _hasJson ??= File.Exists(Entry.JsonPath);

    /// <summary>The first of the recent reports on its day; it carries the name of the day.</summary>
    public bool StartsDay { get; set; }

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (Set(ref _isChecked, value)) _checkedChanged();
        }
    }

    [GeneratedRegex(@"_\d{4}-\d{2}-\d{2}_\d{2}-\d{2}(-\d{2})?(_\d+)?$")]
    private static partial Regex FileName();

    /// <summary>What a screen reader says where a list does not name its rows.</summary>
    public override string ToString() => AccessibleName;
}

/// <summary>One thing that is read or written for a report.</summary>
public sealed class RunStep(string text) : Observable
{
    private bool _isDone;

    public string Text { get; } = text;

    public bool IsDone
    {
        get => _isDone;
        set => Set(ref _isDone, value);
    }
}

/// <summary>One file of a finished report.</summary>
public sealed record ResultFile(string Format, string FileName, string Path, string OpenName);

/// <summary>A label with its value, for example "Memory" and "16 GB".</summary>
public sealed record Fact(string Icon, string Label, string Value);

/// <summary>A part of the health score.</summary>
public sealed record ScorePart(string Name, int? Score, string ScoreText)
{
    public double Bar => Score ?? 0;
}

/// <summary>Something the health check found.</summary>
public sealed record FindingItem(string Title, string Advice, string Severity, string Level)
{
    public override string ToString() => $"{Severity}: {Title}";
}
