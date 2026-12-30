using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.DataCollection;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.App.Tests;

/// <summary>Wear and temperature of a drive. Windows gives the values to administrators only, so here only the way to them is checked.</summary>
public class DiskCounterTests
{
    private const string Storage = @"root\Microsoft\Windows\Storage";

    [Fact]
    public void WindowsFindsEveryDriveByTheNameInTheQuery()
    {
        var warnings = new List<CollectionWarning>();
        var wmi = new WmiClient();
        foreach (WmiRow disk in wmi.Query(Storage, "SELECT ObjectId FROM MSFT_PhysicalDisk", "Test", "Disks", warnings))
        {
            // The computer that holds the drive is answered without administrator rights
            string query = DiskHealthRules.CounterQuery(disk.GetString("ObjectId")).Replace("MSFT_StorageReliabilityCounter", "MSFT_StorageNode");
            Assert.NotEmpty(wmi.Query(Storage, query, "Test", "Node", warnings));
        }

        Assert.Empty(warnings);
    }

    /// <summary>The name of a drive contains the name of the computer and a fixed number of the drive.</summary>
    [Fact]
    public void TheNameOfADriveStaysOutOfTheLog()
    {
        string folder = Directory.CreateTempSubdirectory("sysledger-test-").FullName;
        try
        {
            var logger = new SafeDiagnosticLogger(folder);
            new WmiClient(logger).Query(Storage, DiskHealthRules.CounterQuery("CORP-LT-07"), "Test", "Counters", [], false, DiskHealthRules.CounterQuery("*"));

            DiagnosticWmiRecord record = Assert.Single(logger.GetSnapshot().WmiQueries);
            Assert.Contains("MSFT_StorageReliabilityCounter", record.Query);
            Assert.DoesNotContain("CORP-LT-07", record.Query + record.ErrorMessage);
            Assert.All(Directory.GetFiles(folder), file => Assert.DoesNotContain("CORP-LT-07", File.ReadAllText(file)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
