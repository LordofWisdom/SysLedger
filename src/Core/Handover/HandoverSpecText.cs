using System.Globalization;
using System.Text.RegularExpressions;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.Core.Handover;

/// <summary>
/// Short, human-readable device details for the handover form, for example
/// "2 TB M.2 NVMe SSD, KIOXIA KXG70DEMO2T0" and "32 GB DDR5 5600 MHz (2 × 16 GB, Micron)".
/// Only values read from the device are used; a part that is not known is left out.
/// </summary>
public static partial class HandoverSpecText
{
    private const double GibToGb = 1.073741824;
    private static readonly string[] MissingKeys = ["common.unverified", "common.unknown", "common.unavailable", "common.serialNotProvided"];

    /// <summary>"Not read" texts the collectors store in place of a value, in both report languages.</summary>
    private static readonly HashSet<string> MissingTexts = new(
        new[] { JsonLocalizer.TurkishCode, "en-US" }.Select(l => new JsonLocalizer(l)).SelectMany(l => MissingKeys.Select(k => l.Get(k))),
        StringComparer.OrdinalIgnoreCase);

    /// <summary>The value, or empty when it is a placeholder or a "could not be read" text.</summary>
    public static string Clean(string? value)
    {
        string v = HardwareValueValidator.CleanOrEmpty(value);
        return MissingTexts.Contains(v) ? string.Empty : v;
    }

    /// <summary>Built-in disks only: a USB stick that happened to be plugged in must not end up on a signed form.</summary>
    public static string Storage(CoreInventoryData c, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(c);
        return string.Join(" + ", c.PhysicalDisks
            .Where(d => d.SizeGb > 0 && (d.IsSystemDisk || !d.BusType.Contains("USB", StringComparison.OrdinalIgnoreCase)))
            .Select(d => Disk(d, culture)));
    }

    public static string Memory(CoreInventoryData c, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(c);
        double total = c.InstalledRamGb > 0 ? c.InstalledRamGb : c.TotalRamGb;
        if (total <= 0) return string.Empty;

        string Gb(double v) => v.ToString("0.#", culture) + " GB";
        List<RamModuleInfo> modules = c.RamModules.Where(m => m.CapacityGb > 0).ToList();
        string type = Common(c.RamModules.Select(m => Clean(m.MemoryType)));
        string speed = Common(modules.Select(m => m.ConfiguredSpeedMhz > 0 ? m.ConfiguredSpeedMhz : m.SpeedMhz)
            .Select(s => s > 0 ? s.ToString(CultureInfo.InvariantCulture) + " MHz" : string.Empty));
        string text = string.Join(' ', new[] { Gb(total), type, speed }.Where(s => s.Length > 0));
        if (modules.Count == 0) return text;

        string layout = string.Join(" + ", modules.GroupBy(m => m.CapacityGb).OrderByDescending(g => g.Key).Select(g => $"{g.Count()} × {Gb(g.Key)}"));
        string maker = Common(modules.Select(m => Clean(m.Manufacturer)));
        return $"{text} ({layout}{(maker.Length > 0 ? ", " + maker : string.Empty)})";
    }

    /// <summary>"13th Gen Intel Core i7-13620H" instead of "13th Gen Intel(R) Core(TM) i7-13620H".</summary>
    public static string Processor(string? name) => SpacesRegex().Replace(TrademarkRegex().Replace(Clean(name), " "), " ").Trim();

    /// <summary>Edition and release ("Windows 11 Pro 64-bit, 25H2"); the build number changes monthly and stays in the report.</summary>
    public static string OperatingSystem(string? summary)
    {
        string[] parts = Clean(summary).Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string text = string.Join(", ", parts.Take(2));
        return text.StartsWith("Microsoft Windows", StringComparison.OrdinalIgnoreCase) ? text["Microsoft ".Length..] : text;
    }

    /// <summary>
    /// Size as printed on the disk label. Windows counts in 1024s, so a 2 TB (2048 GB) disk is read as 1907.7 "GB".
    /// </summary>
    public static string DiskSize(double sizeGib, CultureInfo culture)
    {
        double gb = sizeGib * GibToGb;
        if (gb < 995) return Math.Round(gb).ToString("0", culture) + " GB";
        double binary = Math.Round(gb / 1024);
        double tb = Math.Abs((gb / 1024) - binary) < 0.005 * binary ? binary : Math.Round(gb / 1000, 2);
        return tb.ToString("0.##", culture) + " TB";
    }

    private static string Disk(PhysicalDiskInfo d, CultureInfo culture)
    {
        string bus = d.BusType is "NVMe" or "SATA" ? d.BusType : string.Empty;
        string media = Clean(d.MediaType);
        string model = Clean(d.Model);
        string maker = Clean(d.Manufacturer);
        string kind = string.Join(' ', new[] { DiskSize(d.SizeGb, culture), IsDocumentedM2(model) ? "M.2" : string.Empty, bus, media }.Where(s => s.Length > 0));

        // Windows may put the maker at the end ("KXG70DEMO2T0 KIOXIA"); print it once, in front.
        if (maker.Length > 0)
        {
            model = SpacesRegex().Replace(Regex.Replace(model, $@"(?<!\S){Regex.Escape(maker)}(?!\S)", " ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), " ").Trim();
        }

        string name = $"{maker} {model}".Trim();
        return name.Length > 0 ? $"{kind}, {name}" : kind;
    }

    /// <summary>
    /// Windows reports the bus (NVMe) but normally not the shape of the disk. "M.2" is therefore printed only for model
    /// numbers whose maker documents the whole series as M.2; every other disk stays "NVMe SSD".
    /// </summary>
    public static bool IsDocumentedM2(string? model) => !string.IsNullOrWhiteSpace(model) && DocumentedM2Regex().IsMatch(model);

    /// <summary>The value when all entries agree on it, otherwise empty.</summary>
    private static string Common(IEnumerable<string> values)
    {
        List<string> distinct = values.Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToList();
        return distinct.Count == 1 ? distinct[0] : string.Empty;
    }

    // Sources: KIOXIA XG7/XG7-P announcement (2020-11-09); Samsung PM9A1 (MZVL2), 970 EVO Plus, 980 PRO and 990 PRO
    // data sheets; Kingston KC3000 product page.
    [GeneratedRegex(@"(?i)(?<![A-Z0-9])(KXG7[0-9A-Z]|MZVL2|Samsung SSD (970 EVO Plus|980 PRO|990 PRO)|SKC3000[SD])", RegexOptions.CultureInvariant)]
    private static partial Regex DocumentedM2Regex();

    [GeneratedRegex(@"(?i)\((R|TM|C)\)|[®™]", RegexOptions.CultureInvariant)]
    private static partial Regex TrademarkRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpacesRegex();
}
