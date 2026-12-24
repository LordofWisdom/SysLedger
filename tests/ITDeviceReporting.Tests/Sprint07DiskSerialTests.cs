using ITDeviceReporting.Core.Models;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>
/// Windows reports the namespace identifier of an NVMe disk as its serial number. Reports must show the number printed on the disk.
/// </summary>
public sealed class Sprint07DiskSerialTests
{
    private const string Identifier = "0000_0000_0000_0000_0000_DE00_0000_0001.";

    [Theory]
    [InlineData("DEMO12AB34CD        _0000", "DEMO12AB34CD")]
    [InlineData("        DEMO12AB34CD_0000", "DEMO12AB34CD")]
    [InlineData("DEMO12AB34CD56EF78GH_0001", "DEMO12AB34CD56EF78GH")]
    public void NvmeDiskShowsTheNumberOnItsLabel(string adapterSerial, string expected)
    {
        Assert.Equal(expected, HardwareValueValidator.ResolveDiskSerial("NVMe", Identifier, adapterSerial));
    }

    [Theory]
    [InlineData("NVMe", null)]
    [InlineData("NVMe", "")]
    [InlineData("NVMe", "                    _0000")]
    [InlineData("NVMe", "00000000000000000000_0000")]
    [InlineData("NVMe", "DEMO12AB34CD")]
    [InlineData("NVMe", "DEMO12AB34CD56EF78GH99_0000")]
    [InlineData("RAID", "CONTROLLER01        _0000")]
    [InlineData("SATA", "CONTROLLER01        _0000")]
    public void AnythingElseKeepsTheValueFromWindows(string bus, string? adapterSerial)
    {
        Assert.Equal(Identifier, HardwareValueValidator.ResolveDiskSerial(bus, Identifier, adapterSerial));
    }

    [Fact]
    public void UnusableValuesStayEmpty()
    {
        Assert.Equal(string.Empty, HardwareValueValidator.ResolveDiskSerial("SATA", "To be filled by O.E.M.", null));
    }
}
