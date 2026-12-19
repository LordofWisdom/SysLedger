using ITDeviceReporting.Core.Services;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>
/// Windows 10 field finding: NDIS LightWeight Filter instances are returned by NetworkInterface enumeration
/// next to the real adapter and were counted as extra Physical / "connected VPN" adapters.
/// Adapter names below are generic Windows / vendor driver names, not taken from any customer device.
/// </summary>
public sealed class NetworkFilterInterfaceTests
{
    [Theory]
    [InlineData("Ethernet-WFP 802.3 MAC Layer LightWeight Filter-0000", "Intel(R) Ethernet Connection I219-LM-WFP 802.3 MAC Layer LightWeight Filter-0000")]
    [InlineData("Ethernet-WFP Native MAC Layer LightWeight Filter-0000", "Intel(R) Ethernet Connection I219-LM-WFP Native MAC Layer LightWeight Filter-0000")]
    [InlineData("Ethernet-Example VPN NDIS 6.0 LightWeight Filter-0000", "Intel(R) Ethernet Connection I219-LM-Example VPN NDIS 6.0 LightWeight Filter-0000")]
    [InlineData("Ethernet 2-QoS Packet Scheduler-0000", "Example Virtual Ethernet Adapter-QoS Packet Scheduler-0000")]
    [InlineData("Wi-Fi-Native WiFi Filter Driver-0000", "Intel(R) Wi-Fi 6 AX201 160MHz-Native WiFi Filter Driver-0000")]
    [InlineData("Ethernet-Npcap Packet Driver (NPCAP)-0000", "Intel(R) Ethernet Connection-Npcap Packet Driver (NPCAP)-0000")]
    [InlineData("Ethernet-Example Vendor Content Filter-0001", "Intel(R) Ethernet Connection-Example Vendor Content Filter-0001")]
    [InlineData("Local Area Connection* 1", "WAN Miniport (IKEv2)")]
    [InlineData("Local Area Connection* 2", "Microsoft Kernel Debug Network Adapter")]
    public void FilterAndKernelPseudoInterfacesAreExcluded(string name, string description)
    {
        Assert.True(NetworkAdapterClassifier.IsFilterOrNoiseInterface(name, description));
    }

    [Theory]
    [InlineData("Ethernet", "Intel(R) Ethernet Connection I219-LM")]
    [InlineData("Wi-Fi", "Intel(R) Wi-Fi 6 AX201 160MHz")]
    [InlineData("Ethernet 2", "Example VPN Virtual Ethernet Adapter")]
    [InlineData("Ethernet 3", "Example SSL VPN Virtual Adapter")]
    [InlineData("vEthernet (Default Switch)", "Hyper-V Virtual Ethernet Adapter")]
    [InlineData("Microsoft IP-HTTPS Platform Interface", "Microsoft IP-HTTPS Platform Adapter")]
    [InlineData("Ethernet 4", "Example USB 2.5GbE Adapter #2")]
    public void RealAdaptersAreKept(string name, string description)
    {
        Assert.False(NetworkAdapterClassifier.IsFilterOrNoiseInterface(name, description));
    }
}
