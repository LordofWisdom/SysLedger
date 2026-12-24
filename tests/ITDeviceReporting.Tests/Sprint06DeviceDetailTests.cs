using System.Globalization;
using ITDeviceReporting.Core.Handover;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting.Handover;
using Xunit;
using static ITDeviceReporting.Tests.HandoverTestKit;

namespace ITDeviceReporting.Tests;

/// <summary>
/// Sprint-06: readable storage and memory details, and connected equipment that is listed only when it is provably
/// a separate device. All serial numbers, people and organizations are synthetic.
/// </summary>
public sealed class Sprint06DeviceDetailTests
{
    private static readonly JsonLocalizer En = new("en-US");
    private static readonly JsonLocalizer Tr = new("tr-TR");
    private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");

    [Theory]
    [InlineData(1907.7, "2 TB")]     // 2048 GB
    [InlineData(1863.0, "2 TB")]     // 2000 GB
    [InlineData(953.9, "1 TB")]      // 1024 GB
    [InlineData(931.5, "1 TB")]      // 1000 GB
    [InlineData(1788.5, "1,92 TB")]
    [InlineData(3576.0, "3,84 TB")]
    [InlineData(476.9, "512 GB")]
    [InlineData(465.8, "500 GB")]
    [InlineData(238.5, "256 GB")]
    public void DiskSizeIsWrittenAsOnTheLabel(double gib, string expected) =>
        Assert.Equal(expected, HandoverSpecText.DiskSize(gib, TrCulture));

    [Fact]
    public void StorageShowsShapeBusAndMakerOnceAndLeavesUnknownPartsOut()
    {
        static string Text(params PhysicalDiskInfo[] disks) => HandoverSpecText.Storage(new CoreInventoryData { PhysicalDisks = [.. disks] }, TrCulture);

        Assert.Equal("2 TB M.2 NVMe SSD, KIOXIA KXG70DEMO2T0",
            Text(new PhysicalDiskInfo { SizeGb = 1907.7, MediaType = "SSD", BusType = "NVMe", Manufacturer = "KIOXIA", Model = "KXG70DEMO2T0 KIOXIA" }));
        Assert.Equal("1 TB M.2 NVMe SSD, Samsung SSD 990 PRO 1TB",
            Text(new PhysicalDiskInfo { SizeGb = 931.5, MediaType = "SSD", BusType = "NVMe", Manufacturer = "Samsung", Model = "Samsung SSD 990 PRO 1TB" }));
        Assert.Equal("512 GB SATA SSD + 1 TB SATA HDD, Seagate ST1000LM035",
            Text(new PhysicalDiskInfo { SizeGb = 476.9, MediaType = "SSD", BusType = "SATA", Manufacturer = Tr.Get("common.unverified"), Model = Tr.Get("common.unknown") },
                new PhysicalDiskInfo { SizeGb = 931.5, MediaType = "HDD", BusType = "SATA", Manufacturer = "Seagate", Model = "ST1000LM035" }));
        Assert.Empty(Text(new PhysicalDiskInfo { SizeGb = 58, MediaType = "SSD", BusType = "USB", Model = "Stick" }));
    }

    [Theory]
    [InlineData("KXG70DEMO2T0 KIOXIA", true)]
    [InlineData("SAMSUNG MZVL21T0HCLR-00B00", true)]
    [InlineData("SAMSUNG MZQL2960HCJR-00A07", false)] // U.2
    [InlineData("KBG50ZNV512G KIOXIA", false)]        // not documented here
    [InlineData("Some NVMe Disk", false)]
    [InlineData(null, false)]
    public void M2IsOnlyClaimedForDocumentedModels(string? model, bool expected) =>
        Assert.Equal(expected, HandoverSpecText.IsDocumentedM2(model));

    [Fact]
    public void MemoryShowsTotalAndModules()
    {
        static RamModuleInfo M(double gb, string maker = "Micron", int mhz = 5600) =>
            new() { CapacityGb = gb, MemoryType = "DDR5", Manufacturer = maker, ConfiguredSpeedMhz = mhz };
        static string Text(double total, params RamModuleInfo[] modules) =>
            HandoverSpecText.Memory(new CoreInventoryData { InstalledRamGb = total, RamModules = [.. modules] }, TrCulture);

        Assert.Equal("64 GB DDR5 5600 MHz (2 × 32 GB, Micron)", Text(64, M(32), M(32)));
        Assert.Equal("24 GB DDR5 (1 × 16 GB + 1 × 8 GB)", Text(24, M(8, "Samsung", 4800), M(16)));
        Assert.Equal("16 GB", Text(16));
        Assert.Empty(Text(0));
    }

    [Fact]
    public void ProcessorAndSystemNamesAreShortened()
    {
        Assert.Equal("13th Gen Intel Core i7-13620H", HandoverSpecText.Processor("13th Gen Intel(R) Core(TM) i7-13620H"));
        Assert.Equal("Windows 11 Pro 64-bit, 25H2", HandoverSpecText.OperatingSystem("Microsoft Windows 11 Pro 64-bit | 25H2 | 10.0.26200 (Build 26200.1)"));
        Assert.Empty(HandoverSpecText.OperatingSystem(Tr.Get("common.unavailable")));
    }

    private static PeripheralDevice Device(string model, string container, string id = @"USB\VID_046D&PID_0001\1", string maker = "Logitech",
        DataReliability reliability = DataReliability.Verified, bool connected = true, string serial = "") => new()
    {
        Manufacturer = maker, Model = model, ContainerId = container, DeviceId = id, Reliability = reliability, IsConnected = connected, SerialNumber = serial,
    };

    private static List<HandoverItem> External(PeripheralInventoryData p, ILocalizer loc) =>
        HandoverItemBuilder.BuildDetectedItems(CreateReport(withMonitor: false), loc, p).Skip(1).ToList();

    [Fact]
    public void OnlySeparateConnectedDevicesAreListed()
    {
        var p = new PeripheralInventoryData
        {
            Monitors = [new MonitorDetail { Manufacturer = "LG", Model = "LG Demo HD", SerialNumber = Tr.Get("common.serialNotProvided") }, new MonitorDetail { Model = "Panel", IsInternal = true }],
            Keyboards =
            [
                Device("Built-in keyboard", string.Empty),
                Device("Demo Keyboard K1", "{k1}", serial: "KB-DEMO-001"),
                Device("Remote Desktop Keyboard Device", "{rdp}", @"TERMINPUT_BUS\UMB\1"),
                Device("USB Receiver", "{rx}"),
            ],
            Mice =
            [
                Device("Dahili Touchpad", "{t}", @"HID\36B6C003&COL01\5"),
                Device("Demo Gaming Mouse M1", "{m1}"),
                Device("USB Receiver", "{rx}"),
                Device("Old Mouse", "{m2}", connected: false),
            ],
            PowerAndDocks = [Device("Demo Dock D1", "{d}"), Device("USB dock", "{d2}", reliability: DataReliability.Unverified)],
            OtherPeripherals = [Device("MassStorage Device", "{usb}"), Device("Demo Camera", "{cam}")],
        };

        List<HandoverItem> items = External(p, Tr);
        Assert.Equal([HandoverItemType.Monitor, HandoverItemType.Keyboard, HandoverItemType.Mouse, HandoverItemType.Dock], items.Select(i => i.ItemType));
        Assert.Equal(["LG Demo HD", "Demo Keyboard K1", "Demo Gaming Mouse M1", "Demo Dock D1"], items.Select(i => i.Model));
        Assert.Equal(Tr.Get("common.unverified"), items[0].SerialNumber);
        Assert.Equal("KB-DEMO-001", items[1].SerialNumber);
        Assert.All(items, i => Assert.False(HandoverItemBuilder.IsComputer(i)));
    }

    [Fact]
    public void DeviceWithBothRolesIsOneLineAndDriverNamesAreNotProductNames()
    {
        var p = new PeripheralInventoryData
        {
            Keyboards = [Device("Demo K8", "{same}"), Device("HID Keyboard Device", "{x}", reliability: DataReliability.Unverified, maker: En.Get("common.unverified"))],
            Mice = [Device("Demo K8", "{same}")],
        };
        List<HandoverItem> items = External(p, En);
        Assert.Equal(2, items.Count);
        Assert.Equal(En.Get("handover.itemType.KeyboardMouse"), items[0].TypeLabel);
        Assert.Equal(En.Get("common.unverified"), items[1].Model);
    }

    [Fact]
    public void VirtualMachineListsNoEquipmentOfItsHost()
    {
        FullDeviceReport r = CreateReport();
        r.Core.IsVirtualMachine = true;
        Assert.Single(HandoverItemBuilder.BuildDetectedItems(r, En));
    }

    [Fact]
    public void LiveScanAssetNumberAndTotalReachTheForm()
    {
        FullDeviceReport report = CreateReport(withMonitor: false);
        report.Peripherals = null;
        var request = new HandoverFormRequest
        {
            RecipientName = "Demo User",
            AssetTag = " IT-DEMO-7 ",
            ConnectedPeripherals = new PeripheralInventoryData { Mice = [Device("Demo Mouse M1", "{m}")] },
        };

        string text = Fill(report, request);
        Assert.Contains("Demo Mouse M1", text, StringComparison.Ordinal);
        Assert.Contains("IT-DEMO-7", text, StringComparison.Ordinal);
        Assert.Contains(En.Format("handover.standard.total", 2), text, StringComparison.Ordinal);

        // An empty asset number removes the field instead of leaving a blank one.
        request.AssetTag = string.Empty;
        Assert.DoesNotContain(En.Get("handover.standard.assetTag"), Fill(report, request), StringComparison.Ordinal);
    }

    private static string Fill(FullDeviceReport report, HandoverFormRequest request)
    {
        string dir = NewTempDir();
        try
        {
            return DocumentText(File.ReadAllBytes(HandoverFormGenerator.GenerateStandard(report, request, null, null, dir, En).DocxPath));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
