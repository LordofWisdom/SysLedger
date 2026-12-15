namespace ITDeviceReporting.Core.Models;

public sealed class PeripheralInventoryData
{
    public int TotalActiveCount =>
        PowerAndDocks.Count + Monitors.Count + Keyboards.Count + Mice.Count + OtherPeripherals.Count;

    public List<PeripheralDevice> PowerAndDocks { get; set; } = [];
    public List<MonitorDetail> Monitors { get; set; } = [];
    public List<PeripheralDevice> Keyboards { get; set; } = [];
    public List<PeripheralDevice> Mice { get; set; } = [];
    public List<PeripheralDevice> OtherPeripherals { get; set; } = [];
    public List<PeripheralDevice> DisconnectedRegistered { get; set; } = [];
}

public sealed class PeripheralDevice
{
    public string Category { get; set; } = string.Empty;
    public string Manufacturer { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string SerialNumber { get; set; } = string.Empty;
    public string ConnectionType { get; set; } = string.Empty;
    public bool IsConnected { get; set; } = true;
    public string Status { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
    public string ContainerId { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public DataReliability Reliability { get; set; } = DataReliability.Verified;
}

public sealed class MonitorDetail
{
    public string Manufacturer { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string SerialNumber { get; set; } = string.Empty;
    public string ProductCode { get; set; } = string.Empty;
    public bool IsInternal { get; set; }
    public string ScreenSizeInches { get; set; } = string.Empty;
    public string Resolution { get; set; } = string.Empty;
    public string RefreshRateHz { get; set; } = string.Empty;
    public string ConnectionType { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
    public DataReliability Reliability { get; set; } = DataReliability.Verified;
}
