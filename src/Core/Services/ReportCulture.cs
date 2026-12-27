using System.Globalization;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.Core.Services;

/// <summary>
/// Numbers and dates in a report follow the language of the report: "31,7 GB" in Turkish and "31.7 GB" in English.
/// Without this they follow the region set in Windows, so one report could contain both.
/// </summary>
public static class ReportCulture
{
    /// <summary>The region set in Windows. Text that Windows wrote for this region has to be read with it.</summary>
    public static CultureInfo Windows { get; } = CultureInfo.CurrentCulture;

    // Makes sure that Windows is read before Use changes the culture for the first time.
    static ReportCulture()
    {
    }

    /// <summary>Uses the culture of the report until the returned object is disposed.</summary>
    public static IDisposable Use(ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        var scope = new Scope(CultureInfo.CurrentCulture);
        CultureInfo.CurrentCulture = localizer.Culture;
        return scope;
    }

    private sealed class Scope(CultureInfo previous) : IDisposable
    {
        public void Dispose() => CultureInfo.CurrentCulture = previous;
    }
}
