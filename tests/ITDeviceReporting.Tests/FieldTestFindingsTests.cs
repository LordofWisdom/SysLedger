using System.Net.NetworkInformation;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;

namespace ITDeviceReporting.Tests;

/// <summary>Wrong values found in diagnostic packages of two Windows 10 computers.</summary>
public class FieldTestFindingsTests
{
    private static InstalledSoftwareInfo Program(string name, string registry, string file = "") =>
        SoftwareInventoryRules.ToProgram(new UninstallEntry { DisplayName = name, UninstallString = "x" }, "System", registry, "HKLM", file)!;

    [Theory]
    [InlineData("Microsoft Visual C++ 2015-2022 Redistributable (x64) - 14.40.33810", "32-bit", "", "64-bit")]
    [InlineData("Microsoft Visual C++ 2015-2022 Redistributable (x86) - 14.40.33810", "32-bit", "", "32-bit")]
    [InlineData("Google Chrome", "32-bit", "64-bit", "64-bit")]
    [InlineData("Google Chrome", "32-bit", "", "32-bit")]
    [InlineData("Example Tool", "64-bit", "", "64-bit")]
    [InlineData("Example Tool (x86)", "32-bit", "64-bit", "32-bit")]
    [InlineData("Example Tool", "", "", "")]
    public void TheRegistryPartOfTheInstallerIsNotTheArchitectureOfTheProgram(string name, string registry, string file, string expected) =>
        Assert.Equal(expected, Program(name, registry, file).Architecture);

    [Theory]
    [InlineData(@"C:\Program Files\Example\app.exe,0", @"C:\Program Files\Example\app.exe")]
    [InlineData(@"""C:\Program Files\Example\app.exe"",-101", @"C:\Program Files\Example\app.exe")]
    [InlineData(@"C:\Program Files\A, B\app.exe", @"C:\Program Files\A, B\app.exe")]
    [InlineData(@"C:\Program Files\Example\app.ico", null)]
    [InlineData(@"C:\Program Files\Example\unins000.exe", null)]
    [InlineData(@"C:\ProgramData\Package Cache\{1}\VC_redist.x64.exe,0", null)]
    [InlineData(@"C:\Windows\Installer\{1}\app.exe", null)]
    [InlineData(@"\\files.example.test\share\app.exe", null)]
    [InlineData(@"\\?\C:\app.exe", null)]
    [InlineData("app.exe", null)]
    [InlineData(null, null)]
    public void OnlyProgramFilesOnTheComputerAreRead(string? displayIcon, string? expected) =>
        Assert.Equal(expected, ExecutableArchitecture.ProgramFileOf(displayIcon));

    [Theory]
    [InlineData(0x8664, "64-bit")]
    [InlineData(0xAA64, "64-bit")]
    [InlineData(0x014C, "")] // also the value of .NET programs for any processor
    public void TheHeaderOfAProgramNamesItsArchitecture(int machine, string expected)
    {
        byte[] file = new byte[256];
        (file[0], file[1], file[60]) = ((byte)'M', (byte)'Z', 128);
        (file[128], file[129]) = ((byte)'P', (byte)'E');
        BitConverter.TryWriteBytes(file.AsSpan(132), (ushort)machine);
        Assert.Equal(expected, ExecutableArchitecture.Read(new MemoryStream(file)));
    }

    [Fact]
    public void DamagedProgramFilesGiveNoAnswer()
    {
        Assert.Equal("", ExecutableArchitecture.Read(new MemoryStream()));
        byte[] file = new byte[64];
        (file[0], file[1], file[63]) = ((byte)'M', (byte)'Z', 0x7F);
        Assert.Equal("", ExecutableArchitecture.Read(new MemoryStream(file)));
        file[63] = 0xFF;
        Assert.Equal("", ExecutableArchitecture.Read(new MemoryStream(file)));
    }

    [Fact]
    public void TheDirectAccessTunnelOfWindowsIsNotAVpn()
    {
        (_, _, bool isVirtual, bool isVpn) = NetworkAdapterClassifier.Classify("Microsoft IP-HTTPS Platform Interface", "Microsoft IP-HTTPS Platform Adapter", NetworkInterfaceType.Tunnel);
        Assert.False(isVpn);
        Assert.False(NetworkAdapterClassifier.IsListed(isUp: false, isVirtual, isVpn));
        Assert.True(NetworkAdapterClassifier.IsListed(isUp: true, isVirtual, isVpn));
        Assert.True(NetworkAdapterClassifier.Classify("Office", "WireGuard Tunnel", NetworkInterfaceType.Tunnel).IsVpn);
    }

    [Theory]
    [InlineData("Example Agent", "Acronis", SoftwareCategorizer.CatSecurity)]
    [InlineData("Cyber Protect", "", SoftwareCategorizer.CatSecurity)]
    [InlineData("Teams Machine-Wide Installer", "Microsoft Corporation", SoftwareCategorizer.CatOffice)]
    [InlineData("P 310_M 320_Series Software Uninstall", "Ricoh Co., Ltd.", SoftwareCategorizer.CatDriversUtilities)]
    [InlineData("Lightshot", "Skillbrains", SoftwareCategorizer.CatOther)]
    public void ProgramsGetTheirCategory(string name, string publisher, string expected) =>
        Assert.Equal(expected, SoftwareCategorizer.Categorize(name, publisher));

    [Theory]
    [InlineData(new[] { 2 }, "OK")]
    [InlineData(new[] { 3, 5 }, "Degraded, Predictive Failure")]
    [InlineData(new[] { 0 }, "")]
    [InlineData(new int[0], "")]
    public void TheStateOfADriveIsWrittenAsText(int[] codes, string expected) => Assert.Equal(expected, DiskHealthRules.OperationalText(codes));
}
