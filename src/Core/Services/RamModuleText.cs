using ITDeviceReporting.Core.Handover;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.Core.Services;

/// <summary>Text for the installed memory modules.</summary>
public static class RamModuleText
{
    /// <summary>
    /// All modules in one short line; equal modules are counted together:
    /// "2 × 32 GB DDR5 5200 MHz (Rated: 5600 MHz), Micron Technology DEMO32G56C46S5". The slot names are left to the detailed reports.
    /// </summary>
    public static string Compact(CoreInventoryData core, ILocalizer loc)
    {
        ArgumentNullException.ThrowIfNull(core);
        ArgumentNullException.ThrowIfNull(loc);

        List<string> groups = core.RamModules
            .Where(m => m.CapacityGb > 0)
            .GroupBy(m => Describe(m, loc))
            .Select(g => $"{g.Count()} × {g.Key}")
            .ToList();
        return groups.Count > 0 ? string.Join(" + ", groups) : core.RamModulesSummary;
    }

    /// <summary>The speed in use, followed by the rated speed of the module when the two differ. Empty when neither is known.</summary>
    public static string Speed(int configuredMhz, int ratedMhz, ILocalizer loc)
    {
        ArgumentNullException.ThrowIfNull(loc);
        if (configuredMhz > 0 && ratedMhz > 0 && configuredMhz != ratedMhz)
        {
            return $"{configuredMhz} MHz ({(loc.LanguageCode == "tr-TR" ? "Modül" : "Rated")}: {ratedMhz} MHz)";
        }

        int speed = configuredMhz > 0 ? configuredMhz : ratedMhz;
        return speed > 0 ? $"{speed} MHz" : string.Empty;
    }

    private static string Describe(RamModuleInfo m, ILocalizer loc)
    {
        string Join(string separator, params string[] parts) => string.Join(separator, parts.Where(p => p.Length > 0));
        string size = Join(" ", $"{m.CapacityGb:0.#} GB", HandoverSpecText.Clean(m.MemoryType), Speed(m.ConfiguredSpeedMhz, m.SpeedMhz, loc));
        return Join(", ", size, Join(" ", HandoverSpecText.Clean(m.Manufacturer), HandoverSpecText.Clean(m.PartNumber)));
    }
}
