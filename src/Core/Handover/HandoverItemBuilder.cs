using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.Core.Handover;

/// <summary>
/// Turns what SysLedger actually read from the device into handover equipment lines.
/// Only the computer and external monitors are detected; accessories are entered by hand.
/// Values that could not be read are written as the localized "unverified" text, never guessed.
/// </summary>
public static class HandoverItemBuilder
{
    private static readonly string[] Languages = [JsonLocalizer.TurkishCode, "en-US"];

    public static List<HandoverItem> BuildDetectedItems(FullDeviceReport report, ILocalizer loc)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(loc);

        string unverified = loc.Get("common.unverified");
        var items = new List<HandoverItem>();
        CoreInventoryData c = report.Core;

        string serial = ResolveSystemSerial(c);
        string manufacturer = Clean(c.Manufacturer);
        string model = Clean(c.Model);
        items.Add(new HandoverItem
        {
            ItemType = ResolveDeviceItemType(c.DeviceType, c.IsVirtualMachine),
            Manufacturer = manufacturer.Length > 0 ? manufacturer : unverified,
            Model = model.Length > 0 ? model : unverified,
            SerialNumber = serial.Length > 0 ? serial : unverified,
            AssetTag = Clean(report.Handover?.AssetTag),
            ItemName = ComposeName(manufacturer, model, serial, unverified),
            Quantity = 1,
            Source = HandoverItemSource.Detected,
        });

        foreach (MonitorDetail m in report.Peripherals?.Monitors ?? [])
        {
            if (m.IsInternal) continue;

            string mSerial = HardwareValueValidator.CleanOrEmpty(m.SerialNumber);
            string mMan = Clean(m.Manufacturer);
            string mModel = Clean(m.Model);
            items.Add(new HandoverItem
            {
                ItemType = HandoverItemType.Monitor,
                Manufacturer = mMan.Length > 0 ? mMan : unverified,
                Model = mModel.Length > 0 ? mModel : unverified,
                SerialNumber = mSerial.Length > 0 ? mSerial : unverified,
                ItemName = ComposeName(mMan, mModel, mSerial, unverified),
                Quantity = 1,
                Source = HandoverItemSource.Detected,
            });
        }

        return items;
    }

    /// <summary>
    /// Serial only when the multi-source check found or verified it; missing, placeholder or conflicting serials stay empty.
    /// </summary>
    public static string ResolveSystemSerial(CoreInventoryData c)
    {
        ArgumentNullException.ThrowIfNull(c);
        SerialVerificationResult v = c.SerialVerification;
        if (v.Status is SerialVerificationStatus.Verified or SerialVerificationStatus.Detected)
        {
            string resolved = HardwareValueValidator.CleanOrEmpty(v.ResolvedSerial);
            if (resolved.Length > 0) return resolved;
        }

        // Older reports have no verification block; accept the plain serial only if it is not an OEM placeholder.
        if (v.Status == SerialVerificationStatus.Unavailable && v.Sources.Count == 0)
        {
            return HardwareValueValidator.CleanOrEmpty(c.SerialNumber);
        }

        return string.Empty;
    }

    /// <summary>
    /// Maps the localized chassis text written by the collector back to a stable code (both report languages).
    /// </summary>
    public static HandoverItemType ResolveDeviceItemType(string? deviceType, bool isVirtualMachine)
    {
        if (isVirtualMachine || string.IsNullOrWhiteSpace(deviceType)) return HandoverItemType.Other;

        foreach (string lang in Languages)
        {
            var loc = new JsonLocalizer(lang);
            if (Matches(deviceType, loc, "chassis.laptop")) return HandoverItemType.Laptop;
            if (Matches(deviceType, loc, "chassis.desktop") || Matches(deviceType, loc, "chassis.workstation")) return HandoverItemType.Desktop;
            if (Matches(deviceType, loc, "chassis.allInOne")) return HandoverItemType.AllInOne;
            if (Matches(deviceType, loc, "chassis.tablet")) return HandoverItemType.Tablet;
            if (Matches(deviceType, loc, "chassis.server")) return HandoverItemType.Server;
        }

        return HandoverItemType.Other;
    }

    /// <summary>"Manufacturer Model (Serial)" — the pattern used on paper handover forms.</summary>
    public static string ComposeName(string manufacturer, string model, string serial, string unverified)
    {
        // Monitor EDID models often already start with the maker ("Dell U2723QE"); do not repeat it.
        bool modelHasMaker = manufacturer.Length > 0 && model.StartsWith(manufacturer + " ", StringComparison.OrdinalIgnoreCase);
        string name = (modelHasMaker ? model : $"{manufacturer} {model}").Trim();
        if (name.Length == 0) name = unverified;
        return $"{name} ({(serial.Length > 0 ? serial : unverified)})";
    }

    private static bool Matches(string value, JsonLocalizer loc, string key) =>
        string.Equals(value.Trim(), loc.Get(key), StringComparison.OrdinalIgnoreCase);

    private static string Clean(string? value) => HardwareValueValidator.CleanOrEmpty(value);
}
