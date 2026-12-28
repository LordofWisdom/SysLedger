using System.Text.RegularExpressions;
using ITDeviceReporting.Core.Interfaces;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;
using Microsoft.Win32;

namespace ITDeviceReporting.DataCollection;

public sealed partial class WindowsPeripheralCollector : IPeripheralCollector
{
    private readonly WmiClient _wmi;

    public WindowsPeripheralCollector(WmiClient wmi)
    {
        _wmi = wmi;
    }

    public Task<PeripheralInventoryData> CollectAsync(
        ReportOptions options,
        ILocalizer localizer,
        IList<CollectionWarning> warnings,
        CancellationToken cancellationToken)
    {
        return Task.Run(() => CollectInternal(localizer, warnings, cancellationToken), cancellationToken);
    }

    private PeripheralInventoryData CollectInternal(
        ILocalizer loc,
        IList<CollectionWarning> warnings,
        CancellationToken ct)
    {
        var result = new PeripheralInventoryData();
        string notProvided = loc.Get("common.serialNotProvided");
        string connectedText = loc.Get("common.connected");
        string disconnectedText = loc.Get("common.disconnected");

        ct.ThrowIfCancellationRequested();

        // 1. Monitors via EDID + exact per-monitor active display modes (User32)
        CollectMonitors(result, loc, warnings);

        ct.ThrowIfCancellationRequested();

        // 2. PnP Entities (single query; enriched via read-only CfgMgr32 device tree)
        IReadOnlyList<WmiRow> pnpRows = _wmi.Query(
            @"root\cimv2",
            "SELECT Name, Manufacturer, PNPClass, DeviceID, Status, ConfigManagerErrorCode FROM Win32_PnPEntity",
            "Peripherals",
            "Win32_PnPEntity",
            warnings);

        // Pre-filter relevant PnP rows and resolve Win32 CfgMgr32 metadata once
        var mouseContainers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var mouseUsbAncestors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pendingKeyboards = new List<(WmiRow Row, PnpNodeMetadata? Meta, bool IsActive)>();

        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (WmiRow row in pnpRows)
        {
            string name = row.GetString("Name");
            string deviceId = row.GetString("DeviceID");
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(deviceId))
            {
                continue;
            }

            string pnpClass = row.GetString("PNPClass");

            // Never report generic Windows ACPI AC Adapter as hardware manufacturer/model
            if (deviceId.Contains("ACPI0003", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Microsoft AC Adapter", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            bool isDock = DockNameRegex().IsMatch(name);
            bool isKeyboard = pnpClass.Equals("Keyboard", StringComparison.OrdinalIgnoreCase);
            bool isMouse = pnpClass.Equals("Mouse", StringComparison.OrdinalIgnoreCase);
            string? otherCategoryKey = (!isDock && !isKeyboard && !isMouse)
                ? ClassifyOtherPeripheralKey(pnpClass, name, deviceId)
                : null;

            if (!isDock && !isKeyboard && !isMouse && otherCategoryKey is null)
            {
                continue;
            }

            string status = row.GetString("Status");
            int errCode = row.GetInt("ConfigManagerErrorCode") ?? 0;
            PnpNodeMetadata? meta = Win32HardwareNative.ResolvePnpDeviceNode(deviceId);

            // Enforce present-only verification via CfgMgr32 CM_LOCATE_DEVNODE_NORMAL
            bool isPresent = meta?.IsPresent ?? false;
            bool isActive = isPresent && status.Equals("OK", StringComparison.OrdinalIgnoreCase) && errCode == 0;

            if (isKeyboard)
            {
                // Defer keyboards until all mice have been scanned so composite gaming mouse macro endpoints are filtered out
                pendingKeyboards.Add((row, meta, isActive));
                continue;
            }

            if (isDock)
            {
                if (HardwareValueValidator.IsGenericDriverName(name)) continue;
                PeripheralDevice dev = BuildVerifiedPeripheral(
                    loc.Get("periph.cat.dock"),
                    row,
                    meta,
                    isActive,
                    loc,
                    notProvided,
                    connectedText,
                    disconnectedText);
                AddDeduplicated(isActive ? result.PowerAndDocks : result.DisconnectedRegistered, dev, seenKeys);
                continue;
            }

            if (isMouse)
            {
                bool isInternalTouchpad = IsInternalTouchpad(deviceId, meta);
                string categoryLabel = isInternalTouchpad ? loc.Get("periph.cat.touchpad") : loc.Get("periph.cat.mouse");
                PeripheralDevice dev = BuildVerifiedPeripheral(
                    categoryLabel,
                    row,
                    meta,
                    isActive,
                    loc,
                    notProvided,
                    connectedText,
                    disconnectedText,
                    genericFallbackLabel: isInternalTouchpad ? loc.Get("periph.internalTouchpadLabel") : null,
                    connectionOverride: isInternalTouchpad ? loc.Get("periph.conn.internalI2c") : null);

                // Track physical gaming/composite mice so their HID macro keyboard endpoint isn't falsely listed as a Keyboard
                if (isActive && !isInternalTouchpad && IsPureMouseDevice(dev.Model, meta))
                {
                    if (!string.IsNullOrEmpty(meta?.ContainerId))
                    {
                        mouseContainers.Add(meta.ContainerId);
                    }

                    if (!string.IsNullOrEmpty(meta?.AncestorUsbDeviceId))
                    {
                        mouseUsbAncestors.Add(meta.AncestorUsbDeviceId);
                    }
                }

                AddDeduplicated(isActive ? result.Mice : result.DisconnectedRegistered, dev, seenKeys);
                continue;
            }

            if (otherCategoryKey is not null)
            {
                PeripheralDevice dev = BuildVerifiedPeripheral(
                    loc.Get(otherCategoryKey),
                    row,
                    meta,
                    isActive,
                    loc,
                    notProvided,
                    connectedText,
                    disconnectedText);
                AddDeduplicated(isActive ? result.OtherPeripherals : result.DisconnectedRegistered, dev, seenKeys);
            }
        }

        // Process keyboards with full mouse composite & virtual HID filtering
        foreach ((WmiRow row, PnpNodeMetadata? meta, bool isActive) in pendingKeyboards)
        {
            string deviceId = row.GetString("DeviceID");

            // Exclude virtual/system HID hotkey & button controllers (e.g. Intel HID Event Filter, ButtonConverter)
            if (IsVirtualSystemKeyboardNode(deviceId, meta))
            {
                continue;
            }

            // Exclude HID keyboard macro endpoints belonging to a physical Mouse (same ContainerId or physical USB device)
            if (meta is not null &&
                ((!string.IsNullOrEmpty(meta.ContainerId) && mouseContainers.Contains(meta.ContainerId)) ||
                 (!string.IsNullOrEmpty(meta.AncestorUsbDeviceId) && mouseUsbAncestors.Contains(meta.AncestorUsbDeviceId))))
            {
                continue;
            }

            bool isInternalKb = IsInternalKeyboard(deviceId, meta);
            string? connOverride = null;
            if (isInternalKb)
            {
                connOverride = deviceId.StartsWith("ACPI\\", StringComparison.OrdinalIgnoreCase)
                    ? loc.Get("periph.conn.internalAcpi")
                    : loc.Get("periph.conn.internalUsb");
            }

            PeripheralDevice dev = BuildVerifiedPeripheral(
                loc.Get("periph.cat.keyboard"),
                row,
                meta,
                isActive,
                loc,
                notProvided,
                connectedText,
                disconnectedText,
                genericFallbackLabel: isInternalKb ? loc.Get("periph.internalKeyboardLabel") : null,
                connectionOverride: connOverride);

            AddDeduplicated(isActive ? result.Keyboards : result.DisconnectedRegistered, dev, seenKeys);
        }

        ct.ThrowIfCancellationRequested();

        // 3. Printers (strictly excluding virtual/remote-desktop printers)
        CollectPrinters(result, loc, warnings, notProvided, connectedText, disconnectedText, seenKeys);

        return result;
    }

    private void CollectMonitors(PeripheralInventoryData result, ILocalizer loc, IList<CollectionWarning> warnings)
    {
        IReadOnlyList<WmiRow> ids = _wmi.Query(@"root\wmi", "SELECT InstanceName, ManufacturerName, ProductCodeID, SerialNumberID, UserFriendlyName FROM WmiMonitorID", "Peripherals", "WmiMonitorID", warnings, false);
        IReadOnlyList<WmiRow> conns = _wmi.Query(@"root\wmi", "SELECT InstanceName, VideoOutputTechnology FROM WmiMonitorConnectionParams", "Peripherals", "WmiMonitorConnectionParams", warnings, false);
        IReadOnlyList<WmiRow> basics = _wmi.Query(@"root\wmi", "SELECT InstanceName, MaxHorizontalImageSize, MaxVerticalImageSize FROM WmiMonitorBasicDisplayParams", "Peripherals", "WmiMonitorBasicDisplayParams", warnings, false);

        // Query exact per-monitor active display modes via User32 EnumDisplayDevices + EnumDisplaySettings
        List<ActiveDisplayMode> activeModes = Win32HardwareNative.EnumerateActiveDisplays();
        var modeByKey = new Dictionary<string, ActiveDisplayMode>(StringComparer.OrdinalIgnoreCase);
        foreach (ActiveDisplayMode m in activeModes)
        {
            if (!string.IsNullOrEmpty(m.NormalizedMonitorKey))
            {
                modeByKey[m.NormalizedMonitorKey] = m;
            }
        }

        foreach (WmiRow m in ids)
        {
            string instance = m.GetString("InstanceName");
            string normKey = Win32HardwareNative.NormalizeMonitorInstanceKey(instance);
            string mfgCode = EdidHelper.DecodeUInt16String(m.GetRaw("ManufacturerName"));
            string model = EdidHelper.DecodeUInt16String(m.GetRaw("UserFriendlyName"));
            string product = EdidHelper.DecodeUInt16String(m.GetRaw("ProductCodeID"));
            string serial = EdidHelper.DecodeUInt16String(m.GetRaw("SerialNumberID"));
            if (string.IsNullOrWhiteSpace(serial) || HardwareValueValidator.IsOemPlaceholder(serial))
            {
                serial = loc.Get("common.serialNotProvided");
            }

            WmiRow? connRow = conns.FirstOrDefault(c => c.GetString("InstanceName").Equals(instance, StringComparison.OrdinalIgnoreCase));
            long techCode = connRow?.GetLong("VideoOutputTechnology") ?? -1;
            string rawConnLabel = techCode >= 0
                ? EdidHelper.MapVideoOutputTechnology(techCode, out bool isInternal)
                : GuessMonitorInternal(instance, out isInternal);

            // Secondary check via PnP friendly name ("Integrated Monitor") if WMI connection didn't flag internal
            if (!isInternal)
            {
                PnpNodeMetadata? monMeta = Win32HardwareNative.ResolvePnpDeviceNode(normKey);
                if (monMeta is not null &&
                    (monMeta.FriendlyName.Contains("Integrated Monitor", StringComparison.OrdinalIgnoreCase) ||
                     monMeta.BusReportedDesc.Contains("Integrated Monitor", StringComparison.OrdinalIgnoreCase)))
                {
                    isInternal = true;
                }
            }

            string connLabel = EdidHelper.LocalizeVideoOutputTechnology(rawConnLabel, loc.LanguageCode);

            WmiRow? basicRow = basics.FirstOrDefault(b => b.GetString("InstanceName").Equals(instance, StringComparison.OrdinalIgnoreCase));
            string sizeTxt = loc.Get("common.unavailable");
            int wCm = basicRow?.GetInt("MaxHorizontalImageSize") ?? 0;
            int hCm = basicRow?.GetInt("MaxVerticalImageSize") ?? 0;
            if (wCm > 0 && hCm > 0)
            {
                double diagIn = Math.Round(Math.Sqrt(wCm * wCm + hCm * hCm) / 2.54, 1);
                sizeTxt = $"{diagIn:0.#}\"";
            }

            // Match THIS specific monitor's real resolution & refresh rate (NEVER copy another monitor's resolution)
            string resTxt = loc.Get("common.unavailable");
            string hzTxt = loc.Get("common.unavailable");
            DataReliability reliability = DataReliability.Supported;

            if (modeByKey.TryGetValue(normKey, out ActiveDisplayMode? matchedMode))
            {
                resTxt = $"{matchedMode.Width} x {matchedMode.Height}";
                hzTxt = matchedMode.RefreshRateHz > 0 ? $"{matchedMode.RefreshRateHz} Hz" : loc.Get("common.unavailable");
                reliability = DataReliability.Verified;
            }
            else if (ids.Count == 1 && activeModes.Count == 1)
            {
                // Single active monitor & single active display mode -> unambiguous match
                ActiveDisplayMode only = activeModes[0];
                resTxt = $"{only.Width} x {only.Height}";
                hzTxt = only.RefreshRateHz > 0 ? $"{only.RefreshRateHz} Hz" : loc.Get("common.unavailable");
                reliability = DataReliability.Supported;
            }

            string vendor = EdidHelper.ResolveVendorName(mfgCode);
            string resolvedModel = !string.IsNullOrWhiteSpace(model) ? model : product;
            if (string.IsNullOrWhiteSpace(resolvedModel))
            {
                resolvedModel = loc.Get("common.unverified");
                reliability = DataReliability.Unverified;
            }

            result.Monitors.Add(new MonitorDetail
            {
                Manufacturer = string.IsNullOrWhiteSpace(vendor) ? loc.Get("common.unverified") : vendor,
                Model = resolvedModel,
                SerialNumber = serial,
                ProductCode = product,
                IsInternal = isInternal,
                ScreenSizeInches = sizeTxt,
                Resolution = resTxt,
                RefreshRateHz = hzTxt,
                ConnectionType = connLabel,
                DeviceId = instance,
                Reliability = reliability
            });
        }
    }

    private void CollectPrinters(
        PeripheralInventoryData result,
        ILocalizer loc,
        IList<CollectionWarning> warnings,
        string notProvided,
        string connectedText,
        string disconnectedText,
        HashSet<string> seenKeys)
    {
        IReadOnlyList<WmiRow> printers = _wmi.Query(
            @"root\cimv2",
            "SELECT Name, DriverName, PortName, WorkOffline, Local, Network, PrinterStatus FROM Win32_Printer",
            "Peripherals",
            "Printers",
            warnings,
            false);

        string printerCategory = loc.Get("periph.cat.printer");
        string registeredNetText = loc.Get("common.registeredNetwork");

        // Windows lists the printers of the account that runs the program. Printers on a print server belong to one person,
        // so with an administrator account the ones of the person at the computer come from the registry.
        SessionUser person = SessionUser.Current;
        List<(string Name, string Driver, string Port, bool Offline, bool Network)> found = printers
            .Select(p => (p.GetString("Name"), p.GetString("DriverName"), p.GetString("PortName"), p.GetBool("WorkOffline") ?? false, p.GetBool("Network") ?? false))
            .Where(p => !person.IsOtherAccount || !p.Item1.StartsWith(@"\\", StringComparison.Ordinal))
            .ToList();
        if (person.IsOtherAccount)
        {
            found.AddRange(ReadServerPrinters(person, warnings, loc).Select(name => (name, string.Empty, name, false, true)));
        }

        foreach ((string name, string driver, string port, bool offline, bool network) in found)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;

            // Strictly exclude virtual/software/remote-desktop printers
            if (VirtualPrinterRegex().IsMatch(name) ||
                VirtualPrinterRegex().IsMatch(driver) ||
                VirtualPortRegex().IsMatch(port))
            {
                continue;
            }

            bool isTcpIp = port.StartsWith("IP_", StringComparison.OrdinalIgnoreCase);
            bool isWsd = port.StartsWith("WSD-", StringComparison.OrdinalIgnoreCase);
            bool isNet = network || isTcpIp || isWsd || port.StartsWith(@"\\", StringComparison.Ordinal);
            bool isUsb = port.StartsWith("USB", StringComparison.OrdinalIgnoreCase);

            string conn = isWsd
                ? loc.Get("periph.conn.networkWsd")
                : isTcpIp
                    ? loc.Get("periph.conn.networkTcp")
                    : isNet
                        ? loc.Get("periph.conn.network")
                        : isUsb
                            ? "USB"
                            : (string.IsNullOrWhiteSpace(port) ? loc.Get("periph.conn.local") : port);

            string mfg = InferPrinterVendor(name, driver);
            DataReliability rel = !string.IsNullOrEmpty(mfg) && !isNet ? DataReliability.Verified : DataReliability.Supported;

            // Network printer queues cannot be assumed physically online without active probing; label transparently
            string statusText = offline
                ? disconnectedText
                : (isNet ? registeredNetText : connectedText);

            var dev = new PeripheralDevice
            {
                Category = printerCategory,
                Manufacturer = string.IsNullOrEmpty(mfg) ? loc.Get("common.unverified") : mfg,
                Model = name,
                SerialNumber = notProvided,
                ConnectionType = conn,
                IsConnected = !offline,
                Status = statusText,
                DeviceId = port,
                Details = driver,
                Reliability = rel
            };

            AddDeduplicated(offline ? result.DisconnectedRegistered : result.OtherPeripherals, dev, seenKeys);
        }
    }

    /// <summary>The printers a person connected on print servers, as \\server\printer.</summary>
    private static List<string> ReadServerPrinters(SessionUser person, IList<CollectionWarning> warnings, ILocalizer loc)
    {
        try
        {
            if (person.CanReadRegistry)
            {
                using RegistryKey? connections = person.OpenRegistry(@"Printers\Connections");
                // Windows writes the backslashes of the name as commas: ",,server,printer"
                return (connections?.GetSubKeyNames() ?? []).Where(n => n.StartsWith(",,", StringComparison.Ordinal)).Select(n => n.Replace(',', '\\')).ToList();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Reported below
        }

        warnings.Add(new CollectionWarning { Category = "Peripherals", FieldName = "Printers", Reason = loc.Get("warning.userDataUnread") });
        return [];
    }

    private static PeripheralDevice BuildVerifiedPeripheral(
        string category,
        WmiRow row,
        PnpNodeMetadata? meta,
        bool isActive,
        ILocalizer loc,
        string notProvided,
        string connectedText,
        string disconnectedText,
        string? genericFallbackLabel = null,
        string? connectionOverride = null)
    {
        string rawName = row.GetString("Name");
        string rawMfg = row.GetString("Manufacturer");
        string deviceId = row.GetString("DeviceID");
        string usbLookupId = !string.IsNullOrEmpty(meta?.AncestorUsbDeviceId) ? meta.AncestorUsbDeviceId : deviceId;

        // 1. Resolve real product name from hardware bus descriptor before falling back to WMI Name
        string? verifiedModel = PickBestHardwareName(
            meta?.AncestorBusReportedDesc,
            meta?.BusReportedDesc,
            meta?.AncestorFriendlyName,
            meta?.FriendlyName,
            rawName);

        DataReliability reliability;
        string model;
        if (!string.IsNullOrWhiteSpace(verifiedModel))
        {
            model = MultiSpaceRegex().Replace(verifiedModel.Trim(), " ");
            reliability = DataReliability.Verified;
        }
        else if (!string.IsNullOrWhiteSpace(genericFallbackLabel))
        {
            model = genericFallbackLabel;
            reliability = DataReliability.Supported;
        }
        else
        {
            // Raw driver name is generic (e.g. "HID Keyboard Device") -> never present as Verified
            model = string.IsNullOrWhiteSpace(rawName) ? loc.Get("common.unverified") : rawName;
            reliability = DataReliability.Unverified;
        }

        // 2. Resolve real hardware manufacturer (reject generic driver publishers like "Microsoft" or "(Standard keyboards)")
        string mfg = string.Empty;
        if (!HardwareValueValidator.IsGenericDriverManufacturer(rawMfg))
        {
            mfg = HardwareValueValidator.CleanOrEmpty(rawMfg);
        }

        if (string.IsNullOrEmpty(mfg))
        {
            mfg = EdidHelper.ResolveUsbVendor(usbLookupId);
        }

        if (string.IsNullOrEmpty(mfg))
        {
            mfg = InferPeripheralVendorFromModel(model);
        }

        if (string.IsNullOrEmpty(mfg))
        {
            mfg = loc.Get("common.unverified");
            if (reliability == DataReliability.Verified)
            {
                reliability = DataReliability.Supported;
            }
        }

        // 3. Extract genuine hardware serial from physical USB ancestor first, then DeviceID
        string serial = !string.IsNullOrEmpty(meta?.AncestorUsbDeviceId)
            ? EdidHelper.ExtractHardwareSerial(meta.AncestorUsbDeviceId)
            : string.Empty;
        if (string.IsNullOrEmpty(serial))
        {
            serial = EdidHelper.ExtractHardwareSerial(deviceId);
        }

        // Reject trivial placeholder serials like "0001"
        if (HardwareValueValidator.IsOemPlaceholder(serial) || serial.Length < 6)
        {
            serial = string.Empty;
        }

        string conn = !string.IsNullOrWhiteSpace(connectionOverride)
            ? connectionOverride
            : ResolveLocalizedConnection(usbLookupId, loc);

        return new PeripheralDevice
        {
            Category = category,
            Manufacturer = mfg,
            Model = model,
            SerialNumber = string.IsNullOrWhiteSpace(serial) ? notProvided : serial,
            ConnectionType = conn,
            IsConnected = isActive,
            Status = isActive ? connectedText : disconnectedText,
            DeviceId = !string.IsNullOrEmpty(meta?.AncestorUsbDeviceId) ? meta.AncestorUsbDeviceId : deviceId,
            ContainerId = meta?.ContainerId ?? string.Empty,
            Reliability = reliability
        };
    }

    private static string? PickBestHardwareName(params string?[] candidates)
    {
        foreach (string? candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            string cleaned = MultiSpaceRegex().Replace(candidate.Trim(), " ");
            if (HardwareValueValidator.IsOemPlaceholder(cleaned)) continue;
            if (HardwareValueValidator.IsGenericDriverName(cleaned)) continue;
            return cleaned;
        }

        return null;
    }

    private static bool IsVirtualSystemKeyboardNode(string deviceId, PnpNodeMetadata? meta)
    {
        if (deviceId.Contains("INTC816", StringComparison.OrdinalIgnoreCase) ||
            deviceId.Contains("CONVERTEDDEVICE", StringComparison.OrdinalIgnoreCase) ||
            deviceId.StartsWith("ACPI\\PNP0C0E", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (meta is not null)
        {
            if (meta.ParentDeviceId.StartsWith("ButtonConverter\\", StringComparison.OrdinalIgnoreCase) ||
                meta.ParentDeviceDesc.Contains("HID Event Filter", StringComparison.OrdinalIgnoreCase) ||
                meta.ParentDeviceDesc.Contains("Converted Portable Device Control", StringComparison.OrdinalIgnoreCase) ||
                meta.ParentDeviceDesc.Contains("Wireless Radio Control", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsInternalTouchpad(string deviceId, PnpNodeMetadata? meta)
    {
        if (meta is not null)
        {
            if (meta.ParentDeviceDesc.Contains("I2C HID", StringComparison.OrdinalIgnoreCase) ||
                meta.ParentDeviceDesc.Contains("Touchpad", StringComparison.OrdinalIgnoreCase) ||
                meta.ParentDeviceId.StartsWith("ACPI\\", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return deviceId.StartsWith("ACPI\\", StringComparison.OrdinalIgnoreCase) ||
               (deviceId.StartsWith("HID\\", StringComparison.OrdinalIgnoreCase) &&
                !deviceId.Contains("VID_", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsInternalKeyboard(string deviceId, PnpNodeMetadata? meta)
    {
        if (deviceId.StartsWith("ACPI\\", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Internal laptop USB keyboards live in the system container (normalized ContainerId == "")
        if (meta is not null && string.IsNullOrEmpty(meta.ContainerId))
        {
            return true;
        }

        return false;
    }

    private static bool IsPureMouseDevice(string resolvedModel, PnpNodeMetadata? meta)
    {
        string combined = $"{resolvedModel} {meta?.AncestorBusReportedDesc} {meta?.BusReportedDesc}";
        if (combined.Contains("Keyboard", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("Combo", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("Receiver", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("Unifying", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("Bolt", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return combined.Contains("Mouse", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("Trackball", StringComparison.OrdinalIgnoreCase);
    }

    private static string ResolveLocalizedConnection(string deviceId, ILocalizer loc)
    {
        string raw = EdidHelper.ResolveConnectionType(deviceId);
        if (raw == "Internal (ACPI/PS2)") return loc.Get("periph.conn.internalAcpi");
        if (raw == "Unknown") return loc.Get("common.unknown");
        return raw;
    }

    private static string InferPeripheralVendorFromModel(string model)
    {
        if (string.IsNullOrWhiteSpace(model)) return string.Empty;
        string[] known =
        [
            "Logitech", "Razer", "Corsair", "SteelSeries", "HyperX", "Dell", "HP", "Lenovo",
            "Apple", "ASUS", "ROG", "MSI", "Keychron", "Cherry", "Microsoft", "Jabra", "Sony",
            "Sennheiser", "Bose", "Plantronics", "Poly", "Anker", "UGREEN", "CalDigit", "Belkin"
        ];
        foreach (string v in known)
        {
            // Strict word-boundary match so "HP" never matches inside "Touchpad"
            if (Regex.IsMatch(model, $@"\b{Regex.Escape(v)}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                return v == "ROG" ? "ASUS" : v;
            }
        }

        return string.Empty;
    }

    private static string InferPrinterVendor(string name, string driver)
    {
        string combined = $"{name} {driver}";
        string[] known =
        [
            "RICOH", "HP", "Hewlett-Packard", "Canon", "Epson", "Brother", "Xerox",
            "Kyocera", "Lexmark", "Konica Minolta", "Sharp", "Samsung", "OKI", "Toshiba", "Zebra"
        ];
        foreach (string v in known)
        {
            if (Regex.IsMatch(combined, $@"\b{Regex.Escape(v)}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                return v.Equals("Hewlett-Packard", StringComparison.OrdinalIgnoreCase) ? "HP" : v;
            }
        }

        return string.Empty;
    }

    private static string GuessMonitorInternal(string instanceName, out bool isInternal)
    {
        isInternal = instanceName.Contains("LGD", StringComparison.OrdinalIgnoreCase) ||
                     instanceName.Contains("BOE", StringComparison.OrdinalIgnoreCase) ||
                     instanceName.Contains("AUO", StringComparison.OrdinalIgnoreCase) ||
                     instanceName.Contains("CMN", StringComparison.OrdinalIgnoreCase);
        return isInternal ? "Internal Panel" : "External";
    }

    private static string? ClassifyOtherPeripheralKey(string pnpClass, string name, string deviceId)
    {
        if (pnpClass.Equals("Camera", StringComparison.OrdinalIgnoreCase) || pnpClass.Equals("Image", StringComparison.OrdinalIgnoreCase))
            return "periph.cat.camera";

        if (pnpClass.Equals("AudioEndpoint", StringComparison.OrdinalIgnoreCase) &&
            (name.Contains("Headset", StringComparison.OrdinalIgnoreCase) ||
             name.Contains("Headphone", StringComparison.OrdinalIgnoreCase) ||
             name.Contains("USB", StringComparison.OrdinalIgnoreCase) ||
             name.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase)))
            return "periph.cat.audio";

        if (deviceId.StartsWith("USBSTOR\\", StringComparison.OrdinalIgnoreCase))
            return "periph.cat.usbStorage";

        if (pnpClass.Equals("SmartCardReader", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Card Reader", StringComparison.OrdinalIgnoreCase))
            return "periph.cat.cardReader";

        if (pnpClass.Equals("Bluetooth", StringComparison.OrdinalIgnoreCase) &&
            deviceId.StartsWith("BTHENUM\\DEV_", StringComparison.OrdinalIgnoreCase))
            return "periph.cat.bluetooth";

        return null;
    }

    private static void AddDeduplicated(List<PeripheralDevice> target, PeripheralDevice dev, HashSet<string> seenKeys)
    {
        // Prefer physical ContainerId for composite USB/Bluetooth deduplication so multi-interface devices appear once
        string key = !string.IsNullOrEmpty(dev.ContainerId)
            ? $"{dev.Category}|CID:{dev.ContainerId}|{dev.IsConnected}"
            : $"{dev.Category}|{dev.Manufacturer}|{dev.Model}|{dev.DeviceId}|{dev.IsConnected}";

        if (seenKeys.Add(key))
        {
            target.Add(dev);
        }
    }

    [GeneratedRegex(@"(?i)\b(dock|docking|thunderbolt\s+dock|usb-c\s+hub|wd19|wd22|tb16|thinkpad\s+.*dock|hp\s+.*dock)\b", RegexOptions.CultureInvariant)]
    private static partial Regex DockNameRegex();

    [GeneratedRegex(@"(?i)(Microsoft Print to PDF|Microsoft XPS|OneNote|Fax|Root Print Queue|RustDesk|AnyDesk|TeamViewer|Adobe PDF|Foxit|CutePDF|PDFCreator|Bullzip|Send To)", RegexOptions.CultureInvariant)]
    private static partial Regex VirtualPrinterRegex();

    [GeneratedRegex(@"(?i)^(nul:|PORTPROMPT:|AD_Port|RustDesk\s*Printer|SHRFAX:)", RegexOptions.CultureInvariant)]
    private static partial Regex VirtualPortRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiSpaceRegex();
}
