using System.Text.RegularExpressions;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.Core.Handover;

/// <summary>
/// Turns what SysLedger actually read from the device into handover equipment lines.
/// The computer, external monitors, keyboards, mice and docks are detected; chargers, cables and the like are entered by hand.
/// Values that could not be read are written as the localized "unverified" text, never guessed.
/// </summary>
public static partial class HandoverItemBuilder
{
    private static readonly string[] Languages = [JsonLocalizer.TurkishCode, "en-US"];

    public static List<HandoverItem> BuildDetectedItems(FullDeviceReport report, ILocalizer loc, PeripheralInventoryData? peripherals = null)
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

        // A virtual machine has no equipment of its own; what it "sees" belongs to the host.
        if (!c.IsVirtualMachine) AddExternalEquipment(items, peripherals ?? report.Peripherals, loc, unverified);
        return items;
    }

    /// <summary>The computer itself, as opposed to a connected monitor, mouse or accessory.</summary>
    public static bool IsComputer(HandoverItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Source == HandoverItemSource.Detected &&
            item.ItemType is not (HandoverItemType.Monitor or HandoverItemType.Keyboard or HandoverItemType.Mouse or HandoverItemType.Dock);
    }

    /// <summary>
    /// A connected keyboard or mouse that is provably a separate device: it answers over USB or Bluetooth with a vendor id
    /// and has its own container. Built-in keyboards and touchpads share the computer's container.
    /// </summary>
    public static bool IsExternalInput(PeripheralDevice d)
    {
        ArgumentNullException.ThrowIfNull(d);
        return d.IsConnected && d.ContainerId.Length > 0 && d.DeviceId.Contains("VID", StringComparison.OrdinalIgnoreCase) && !IsWirelessReceiver(d);
    }

    /// <summary>A shared USB receiver does not tell which keyboard or mouse is paired with it, so it is never listed as one.</summary>
    public static bool IsWirelessReceiver(PeripheralDevice d)
    {
        ArgumentNullException.ThrowIfNull(d);
        return ReceiverRegex().IsMatch(d.Model);
    }

    private static void AddExternalEquipment(List<HandoverItem> items, PeripheralInventoryData? p, ILocalizer loc, string unverified)
    {
        if (p is null) return;

        foreach (MonitorDetail m in p.Monitors.Where(m => !m.IsInternal))
        {
            items.Add(Detected(HandoverItemType.Monitor, m.Manufacturer, m.Model, m.SerialNumber, unverified));
        }

        List<PeripheralDevice> keyboards = p.Keyboards.Where(IsExternalInput).ToList();
        List<PeripheralDevice> mice = p.Mice.Where(IsExternalInput).ToList();
        foreach (PeripheralDevice k in keyboards)
        {
            HandoverItem item = Input(HandoverItemType.Keyboard, k);

            // One physical device that reports both roles (for example a keyboard with mouse keys) is one line.
            if (mice.RemoveAll(m => string.Equals(m.ContainerId, k.ContainerId, StringComparison.OrdinalIgnoreCase)) > 0 &&
                !k.Model.Contains("keyboard", StringComparison.OrdinalIgnoreCase))
            {
                item.TypeLabel = loc.Get("handover.itemType.KeyboardMouse");
            }

            items.Add(item);
        }

        items.AddRange(mice.Select(m => Input(HandoverItemType.Mouse, m)));
        items.AddRange(p.PowerAndDocks.Where(d => d.IsConnected && d.Reliability != DataReliability.Unverified)
            .Select(d => Detected(HandoverItemType.Dock, d.Manufacturer, d.Model, d.SerialNumber, unverified)));

        // A driver name such as "HID Keyboard Device" is not a product name.
        HandoverItem Input(HandoverItemType type, PeripheralDevice d) =>
            Detected(type, d.Manufacturer, d.Reliability == DataReliability.Unverified ? string.Empty : d.Model, d.SerialNumber, unverified);
    }

    private static HandoverItem Detected(HandoverItemType type, string manufacturer, string model, string serial, string unverified)
    {
        string man = Clean(manufacturer);
        string mod = Clean(model);
        string ser = Clean(serial);
        return new HandoverItem
        {
            ItemType = type,
            Manufacturer = man.Length > 0 ? man : unverified,
            Model = mod.Length > 0 ? mod : unverified,
            SerialNumber = ser.Length > 0 ? ser : unverified,
            ItemName = ComposeName(man, mod, ser, unverified),
            Quantity = 1,
            Source = HandoverItemSource.Detected,
        };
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
        return $"{ComposeDescription(manufacturer, model, unverified)} ({(serial.Length > 0 ? serial : unverified)})";
    }

    /// <summary>"Manufacturer Model" for forms that print the serial number in its own column.</summary>
    public static string ComposeDescription(string manufacturer, string model, string unverified)
    {
        ArgumentNullException.ThrowIfNull(manufacturer);
        ArgumentNullException.ThrowIfNull(model);

        // A missing part is stored as the localized "unverified" text; print it once, not "Unverified Unverified".
        if (manufacturer == unverified) manufacturer = string.Empty;
        if (model == unverified) model = string.Empty;

        // Monitor EDID models often already start with the maker ("Dell U2723QE"); do not repeat it.
        bool modelHasMaker = manufacturer.Length > 0 && model.StartsWith(manufacturer + " ", StringComparison.OrdinalIgnoreCase);
        string name = (modelHasMaker ? model : $"{manufacturer} {model}").Trim();
        return name.Length == 0 ? unverified : name;
    }

    private static bool Matches(string value, JsonLocalizer loc, string key) =>
        string.Equals(value.Trim(), loc.Get(key), StringComparison.OrdinalIgnoreCase);

    private static string Clean(string? value) => HandoverSpecText.Clean(value);

    [GeneratedRegex(@"(?i)\b(receiver|unifying|bolt|dongle|2\.4\s?g(hz)?)\b", RegexOptions.CultureInvariant)]
    private static partial Regex ReceiverRegex();
}
