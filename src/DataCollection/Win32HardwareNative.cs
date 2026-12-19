using System.Runtime.InteropServices;
using System.Text;
using ITDeviceReporting.Core.Models;

namespace ITDeviceReporting.DataCollection;

public sealed record PnpNodeMetadata(
    bool IsPresent,
    string BusReportedDesc,
    string FriendlyName,
    string DeviceDesc,
    string Manufacturer,
    string ContainerId,
    string ParentDeviceId,
    string ParentDeviceDesc,
    string AncestorUsbDeviceId,
    string AncestorBusReportedDesc,
    string AncestorFriendlyName);

public sealed record ActiveDisplayMode(
    string DisplayName,
    string AdapterName,
    int Width,
    int Height,
    int RefreshRateHz,
    string MonitorDeviceId,
    string NormalizedMonitorKey,
    bool IsPrimary);

/// <summary>
/// Strictly read-only Win32 API helpers for PnP device tree inspection (CfgMgr32),
/// per-monitor active display modes (User32), and non-admin BitLocker shell status (Shell32).
/// </summary>
public static class Win32HardwareNative
{
    private const uint CrSuccess = 0;
    private const uint CmLocateDevNodeNormal = 0x00000000;
    private const uint DevPropTypeGuid = 13;
    private const uint DevPropTypeString = 18;
    private const int EnumCurrentSettings = -1;
    private const int DisplayDeviceAttachedToDesktop = 0x00000001;
    private const int DisplayDevicePrimaryDevice = 0x00000004;
    private const uint EddGetDeviceInterfaceName = 0x00000001;

    private static readonly Guid SystemContainerGuid = new("00000000-0000-0000-ffff-ffffffffffff");

    private static readonly DEVPROPKEY DevpkeyBusReportedDeviceDesc = new(new Guid("540b947e-8b40-45bc-a8a2-6a0b894cbda2"), 4);
    private static readonly DEVPROPKEY DevpkeyDeviceDesc = new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 2);
    private static readonly DEVPROPKEY DevpkeyManufacturer = new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 13);
    private static readonly DEVPROPKEY DevpkeyFriendlyName = new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);
    private static readonly DEVPROPKEY DevpkeyParent = new(new Guid("4340a6c5-93fa-4706-972c-7b648008a5a7"), 8);
    private static readonly DEVPROPKEY DevpkeyContainerId = new(new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), 2);

    [StructLayout(LayoutKind.Sequential)]
    private struct DEVPROPKEY(Guid fmtid, uint pid)
    {
        public Guid Fmtid = fmtid;
        public uint Pid = pid;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFirmwareType(out int firmwareType);

    /// <summary>
    /// Boot firmware of the running Windows instance via kernel32 GetFirmwareType (Windows 8+, no admin rights):
    /// "UEFI", "Legacy BIOS", or empty when unknown. Distinguishes "Secure Boot off" from "Secure Boot impossible (legacy boot)".
    /// </summary>
    public static string GetBootFirmwareType()
    {
        try
        {
            if (GetFirmwareType(out int type))
            {
                return type switch
                {
                    1 => "Legacy BIOS",
                    2 => "UEFI",
                    _ => string.Empty
                };
            }
        }
        catch (EntryPointNotFoundException) { }
        catch (DllNotFoundException) { }

        return string.Empty;
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Locate_DevNodeW(out uint pdnDevInst, string pDeviceID, uint ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_DevNode_PropertyW(
        uint dnDevInst,
        ref DEVPROPKEY propertyKey,
        out uint propertyType,
        byte[]? propertyBuffer,
        ref uint propertyBufferSize,
        uint ulFlags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion;
        public short dmDriverVersion;
        public short dmSize;
        public short dmDriverExtra;
        public int dmFields;
        public int dmPositionX;
        public int dmPositionY;
        public int dmDisplayOrientation;
        public int dmDisplayFixedOutput;
        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel;
        public int dmPelsWidth;
        public int dmPelsHeight;
        public int dmDisplayFlags;
        public int dmDisplayFrequency;
        public int dmICMMethod;
        public int dmICMIntent;
        public int dmMediaType;
        public int dmDitherType;
        public int dmReserved1;
        public int dmReserved2;
        public int dmPanningWidth;
        public int dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplayDevices(string? lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PROPERTYKEY
    {
        public Guid Fmtid;
        public uint Pid;
    }

    [ComImport]
    [Guid("7E9FB0D3-919F-4307-AB2E-9B1860310C93")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem2
    {
        void BindToHandler();
        void GetParent();
        void GetDisplayName();
        void GetAttributes();
        void Compare();
        void GetPropertyStore();
        void GetPropertyStoreWithCreateObject();
        void GetPropertyStoreForKeys();
        void GetPropertyDescriptionList();
        void Update();
        void GetProperty();
        void GetCLSID();
        void GetFileTime();
        [PreserveSig]
        int GetInt32(ref PROPERTYKEY key, out int pi);
    }

    [DllImport("propsys.dll", CharSet = CharSet.Unicode)]
    private static extern int PSGetPropertyKeyFromName(string pszName, out PROPERTYKEY ppropkey);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(
        string pszPath,
        IntPtr pbc,
        ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItem2? ppv);

    /// <summary>
    /// Queries a PnP device node and walks up its immediate hardware ancestors (HID -> USB/BTH interface -> physical device)
    /// to obtain present-only status, bus-reported hardware product name, and container ID.
    /// </summary>
    public static PnpNodeMetadata? ResolvePnpDeviceNode(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return null;

        try
        {
            uint rc = CM_Locate_DevNodeW(out uint devInst, deviceId, CmLocateDevNodeNormal);
            if (rc != CrSuccess)
            {
                return new PnpNodeMetadata(
                    IsPresent: false,
                    BusReportedDesc: string.Empty,
                    FriendlyName: string.Empty,
                    DeviceDesc: string.Empty,
                    Manufacturer: string.Empty,
                    ContainerId: string.Empty,
                    ParentDeviceId: string.Empty,
                    ParentDeviceDesc: string.Empty,
                    AncestorUsbDeviceId: string.Empty,
                    AncestorBusReportedDesc: string.Empty,
                    AncestorFriendlyName: string.Empty);
            }

            string busDesc = ReadDevNodeString(devInst, DevpkeyBusReportedDeviceDesc);
            string friendly = ReadDevNodeString(devInst, DevpkeyFriendlyName);
            string devDesc = ReadDevNodeString(devInst, DevpkeyDeviceDesc);
            string mfg = ReadDevNodeString(devInst, DevpkeyManufacturer);
            string container = NormalizeContainerId(ReadDevNodeGuid(devInst, DevpkeyContainerId));
            string parentId = ReadDevNodeString(devInst, DevpkeyParent);

            string parentDesc = string.Empty;
            string ancestorUsbId = string.Empty;
            string ancestorBus = string.Empty;
            string ancestorFriendly = string.Empty;

            // Only walk up to parent hardware device when the current node is a child interface (HID\, USB\...&MI_..., etc.).
            // Never climb out of a physical Bluetooth device (BTHENUM\DEV_, BTHLE\DEV_) into the host USB Bluetooth radio,
            // nor out of a non-composite physical USB device into an external USB hub.
            bool alreadyPhysicalEndpoint =
                deviceId.StartsWith("BTHENUM\\DEV_", StringComparison.OrdinalIgnoreCase) ||
                deviceId.StartsWith("BTHLE\\DEV_", StringComparison.OrdinalIgnoreCase) ||
                (deviceId.StartsWith("USB\\VID_", StringComparison.OrdinalIgnoreCase) &&
                 !deviceId.Contains("&MI_", StringComparison.OrdinalIgnoreCase));

            string currentAncestorId = alreadyPhysicalEndpoint ? string.Empty : parentId;
            for (int depth = 0; depth < 3 && !string.IsNullOrWhiteSpace(currentAncestorId); depth++)
            {
                if (IsStopAncestor(currentAncestorId)) break;
                if (CM_Locate_DevNodeW(out uint pInst, currentAncestorId, CmLocateDevNodeNormal) != CrSuccess) break;

                string pDesc = ReadDevNodeString(pInst, DevpkeyDeviceDesc);
                // Stop if we reached an external/generic USB hub or Bluetooth radio enumerator
                if (pDesc.Contains("USB Hub", StringComparison.OrdinalIgnoreCase) ||
                    pDesc.Contains("Generic SuperSpeed", StringComparison.OrdinalIgnoreCase) ||
                    pDesc.Contains("Bluetooth Enumerator", StringComparison.OrdinalIgnoreCase) ||
                    pDesc.Contains("Bluetooth Adapter", StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }

                string pBus = ReadDevNodeString(pInst, DevpkeyBusReportedDeviceDesc);
                string pFriendly = ReadDevNodeString(pInst, DevpkeyFriendlyName);

                if (depth == 0)
                {
                    parentDesc = pDesc;
                }

                if (string.IsNullOrEmpty(container))
                {
                    container = NormalizeContainerId(ReadDevNodeGuid(pInst, DevpkeyContainerId));
                }

                // Prefer the physical device node (non-MI_ USB/BTH parent) for serial & product string
                if (currentAncestorId.StartsWith("USB\\VID_", StringComparison.OrdinalIgnoreCase) &&
                    !currentAncestorId.Contains("&MI_", StringComparison.OrdinalIgnoreCase))
                {
                    ancestorUsbId = currentAncestorId;
                }
                else if (string.IsNullOrEmpty(ancestorUsbId) &&
                         (currentAncestorId.StartsWith("USB\\VID_", StringComparison.OrdinalIgnoreCase) ||
                          currentAncestorId.StartsWith("BTHENUM\\", StringComparison.OrdinalIgnoreCase) ||
                          currentAncestorId.StartsWith("BTHLE\\", StringComparison.OrdinalIgnoreCase)))
                {
                    ancestorUsbId = currentAncestorId;
                }

                if (!string.IsNullOrWhiteSpace(pBus) && !HardwareValueValidator.IsGenericDriverName(pBus))
                {
                    ancestorBus = pBus;
                }

                if (!string.IsNullOrWhiteSpace(pFriendly) && !HardwareValueValidator.IsGenericDriverName(pFriendly))
                {
                    ancestorFriendly = pFriendly;
                }

                // Stop walking once we reached a non-composite physical USB/Bluetooth parent
                if (!string.IsNullOrEmpty(ancestorUsbId) &&
                    !currentAncestorId.Contains("&MI_", StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }

                currentAncestorId = ReadDevNodeString(pInst, DevpkeyParent);
            }

            return new PnpNodeMetadata(
                IsPresent: true,
                BusReportedDesc: busDesc,
                FriendlyName: friendly,
                DeviceDesc: devDesc,
                Manufacturer: mfg,
                ContainerId: container,
                ParentDeviceId: parentId,
                ParentDeviceDesc: parentDesc,
                AncestorUsbDeviceId: ancestorUsbId,
                AncestorBusReportedDesc: ancestorBus,
                AncestorFriendlyName: ancestorFriendly);
        }
        catch
        {
            return null;
        }
    }

    private static bool IsStopAncestor(string instanceId)
    {
        return instanceId.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase) ||
               instanceId.StartsWith("HTREE\\", StringComparison.OrdinalIgnoreCase) ||
               instanceId.StartsWith("ROOT\\", StringComparison.OrdinalIgnoreCase) ||
               instanceId.StartsWith("BTH\\MS_BTHBRB", StringComparison.OrdinalIgnoreCase) ||
               instanceId.Contains("ROOT_HUB", StringComparison.OrdinalIgnoreCase) ||
               instanceId.StartsWith("USB\\VID_0000", StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeContainerId(string guidText)
    {
        if (string.IsNullOrWhiteSpace(guidText)) return string.Empty;
        if (Guid.TryParse(guidText, out Guid g))
        {
            if (g == Guid.Empty || g == SystemContainerGuid)
            {
                return string.Empty;
            }

            return g.ToString("D");
        }

        return string.Empty;
    }

    private static string ReadDevNodeString(uint devInst, DEVPROPKEY key)
    {
        uint propType = 0;
        uint size = 0;
        uint probeRc = CM_Get_DevNode_PropertyW(devInst, ref key, out propType, null, ref size, 0);
        if ((probeRc != CrSuccess && size == 0) || size < 2 || propType != DevPropTypeString) return string.Empty;

        byte[] buffer = new byte[size];
        if (CM_Get_DevNode_PropertyW(devInst, ref key, out propType, buffer, ref size, 0) != CrSuccess)
        {
            return string.Empty;
        }

        return Encoding.Unicode.GetString(buffer).TrimEnd('\0').Trim();
    }

    private static string ReadDevNodeGuid(uint devInst, DEVPROPKEY key)
    {
        uint propType = 0;
        uint size = 0;
        uint probeRc = CM_Get_DevNode_PropertyW(devInst, ref key, out propType, null, ref size, 0);
        if ((probeRc != CrSuccess && size == 0) || size < 16 || propType != DevPropTypeGuid) return string.Empty;

        byte[] buffer = new byte[size];
        if (CM_Get_DevNode_PropertyW(devInst, ref key, out propType, buffer, ref size, 0) != CrSuccess)
        {
            return string.Empty;
        }

        return new Guid(buffer.AsSpan(0, 16)).ToString("D");
    }

    /// <summary>
    /// Enumerates all actively attached displays and their individual real resolution and refresh rate.
    /// </summary>
    public static List<ActiveDisplayMode> EnumerateActiveDisplays()
    {
        var result = new List<ActiveDisplayMode>();
        try
        {
            for (uint i = 0; i < 64; i++)
            {
                var adapter = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
                if (!EnumDisplayDevices(null, i, ref adapter, 0)) break;
                if ((adapter.StateFlags & DisplayDeviceAttachedToDesktop) == 0) continue;

                var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };
                if (!EnumDisplaySettings(adapter.DeviceName, EnumCurrentSettings, ref dm)) continue;
                if (dm.dmPelsWidth <= 0 || dm.dmPelsHeight <= 0) continue;

                bool isPrimary = (adapter.StateFlags & DisplayDevicePrimaryDevice) != 0;
                bool addedMonitor = false;

                for (uint j = 0; j < 16; j++)
                {
                    var mon = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
                    if (!EnumDisplayDevices(adapter.DeviceName, j, ref mon, EddGetDeviceInterfaceName)) break;
                    if ((mon.StateFlags & 0x00000001) == 0) continue; // DISPLAY_DEVICE_ACTIVE

                    string normalizedKey = NormalizeMonitorInstanceKey(mon.DeviceID);
                    result.Add(new ActiveDisplayMode(
                        DisplayName: adapter.DeviceName,
                        AdapterName: adapter.DeviceString,
                        Width: dm.dmPelsWidth,
                        Height: dm.dmPelsHeight,
                        RefreshRateHz: dm.dmDisplayFrequency,
                        MonitorDeviceId: mon.DeviceID,
                        NormalizedMonitorKey: normalizedKey,
                        IsPrimary: isPrimary));
                    addedMonitor = true;
                }

                if (!addedMonitor)
                {
                    result.Add(new ActiveDisplayMode(
                        DisplayName: adapter.DeviceName,
                        AdapterName: adapter.DeviceString,
                        Width: dm.dmPelsWidth,
                        Height: dm.dmPelsHeight,
                        RefreshRateHz: dm.dmDisplayFrequency,
                        MonitorDeviceId: string.Empty,
                        NormalizedMonitorKey: string.Empty,
                        IsPrimary: isPrimary));
                }
            }
        }
        catch
        {
            // Fallback handled gracefully by caller
        }

        return result;
    }

    /// <summary>
    /// Normalizes both Win32 monitor interface IDs (\\?\DISPLAY#CMN162C#5&amp;318cb9ef&amp;0&amp;UID4354#{guid})
    /// and WMI WmiMonitorID InstanceNames (DISPLAY\CMN162C\5&amp;318cb9ef&amp;0&amp;UID4354_0)
    /// into a canonical key: DISPLAY\CMN162C\5&amp;318CB9EF&amp;0&amp;UID4354.
    /// </summary>
    public static string NormalizeMonitorInstanceKey(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        string s = raw.Trim();
        if (s.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            s = s[4..];
        }

        int guidIdx = s.IndexOf("#{", StringComparison.Ordinal);
        if (guidIdx > 0)
        {
            s = s[..guidIdx];
        }

        s = s.Replace('#', '\\');

        int underscoreIdx = s.LastIndexOf('_');
        if (underscoreIdx > 0 && underscoreIdx == s.Length - 2 && char.IsDigit(s[^1]))
        {
            s = s[..underscoreIdx];
        }

        return s.ToUpperInvariant();
    }

    /// <summary>
    /// Reads System.Volume.BitLockerProtection for a drive root (e.g. "C:\") without requiring administrator rights.
    /// Values: 1=On, 2=Off, 3=Encrypting, 4=Decrypting, 5=Suspended, 6=Locked, 8=WaitingForActivation.
    /// </summary>
    public static int? QueryBitLockerShellProtection(string driveRoot)
    {
        try
        {
            if (PSGetPropertyKeyFromName("System.Volume.BitLockerProtection", out PROPERTYKEY pkey) != 0)
            {
                return null;
            }

            Guid iidShellItem2 = new("7E9FB0D3-919F-4307-AB2E-9B1860310C93");
            int hr = SHCreateItemFromParsingName(driveRoot, IntPtr.Zero, ref iidShellItem2, out IShellItem2? item);
            if (hr != 0 || item is null) return null;

            try
            {
                if (item.GetInt32(ref pkey, out int val) == 0 && val > 0)
                {
                    return val;
                }
            }
            finally
            {
                Marshal.ReleaseComObject(item);
            }
        }
        catch
        {
            // Optional non-admin fallback
        }

        return null;
    }
}
