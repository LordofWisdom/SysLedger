using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using ITDeviceReporting.App;
using ITDeviceReporting.App.ViewModels;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.App.Tests;

/// <summary>The report folder can be on a server where others write. Whatever is in it, the window opens and stays inside it.</summary>
[Collection(AppHost.Name)]
public sealed class HostileFolderTests(AppHost host)
{
    [Fact]
    public void AListThatPointsElsewhereOpensNothingThere() => Use(root =>
    {
        string outside = Directory.CreateDirectory(Path.Combine(root + "-outside")).FullName;
        string secret = Path.Combine(outside, "secret.pdf");
        File.WriteAllText(secret, "%PDF-1.7 secret %%EOF");
        ChangeList(root, reports =>
        {
            string[] places = [secret, Path.Combine(root, "..", Path.GetFileName(outside), "secret.pdf"), @"\\files.example.test\share\secret.pdf", "file:///C:/Windows/win.ini", @"C:\Windows\System32\calc.exe", @"\\?\C:\Windows\win.ini", "PDF:secret.pdf"];
            for (int i = 0; i < places.Length; i++) reports[i % reports.Count]!["PdfPath"] = places[i];
        });
    }, (root, model) =>
    {
        Assert.NotEmpty(model.Reports);
        Assert.All(model.Reports, r => Assert.True(r.Entry.PdfPath.Length == 0 || PathSecurity.IsPathSafelyInsideRoot(root, r.Entry.PdfPath), r.Entry.PdfPath));
        Assert.True(File.Exists(Path.Combine(root + "-outside", "secret.pdf")));
    });

    [Fact]
    public void StrangeValuesInTheListAreShownAsText() => Use(root => ChangeList(root, reports =>
    {
        reports[0]!["DisplayName"] = "<script>alert(1)</script>\r\n{Binding Secret}\0\u202Efdp.exe";
        reports[1]!["DisplayName"] = new string('W', 50_000);
        reports[2]!["ComputerName"] = "{0}{1}{99}";
        reports[2]!["DisplayName"] = "{0}{1}{99}";
        reports[3]!["Mode"] = 999;
        reports[3]!["HealthScore"] = int.MinValue;
        reports[4]!["CreatedAt"] = "0001-01-01T00:00:00+00:00";
        reports[5]!["CreatedAt"] = "9999-12-31T23:59:59+00:00";
        reports[6]!["Id"] = reports[5]!["Id"]!.GetValue<string>();
    }), (_, model) =>
    {
        Assert.Equal(7, model.Reports.Count);
        foreach (string page in (string[])["Home", "Device", "Reports"])
        {
            model.Page = page;
            AppHost.Settle();
        }

        foreach (ReportItem item in model.Reports.ToList())
        {
            model.Selected = item;
            AppHost.Settle();
        }

        model.Search = "{0}";
        Assert.Single(model.Reports);
    });

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"Reports\":null}")]
    [InlineData("{\"Reports\":[null,{\"Id\":null}]}")]
    [InlineData("{\"Reports\":[{\"Id\":\"x\",\"PdfPath\":\"\\u0000\",\"JsonPath\":\"\\u0000.json\"}]}")]
    public void ADamagedListNeverStopsTheWindow(string list) => Use(root => File.WriteAllText(Path.Combine(root, "Reports_Index.json"), list), (_, model) =>
    {
        model.Page = "Reports";
        AppHost.Settle();
        Assert.False(model.IsRunning);
    });

    /// <summary>Every part of a report is removed or replaced once; the device page and the preview have to live with it.</summary>
    [Fact]
    public void ADamagedReportNeverStopsTheWindow()
    {
        string[] changes = ["null", "\"text\"", "[]", "{}", "-1"];
        foreach (string change in changes)
        {
            Use(root =>
            {
                string[] files = Directory.GetFiles(Path.Combine(root, "Archive"), "*.json");
                for (int i = 0; i < files.Length; i++)
                {
                    JsonObject report = JsonNode.Parse(File.ReadAllText(files[i]))!.AsObject();
                    string[] parts = ["Core", "Health", "Files", "Warnings", "Peripherals", "Telemetry", "GeneratedAt"];
                    report[parts[i % parts.Length]] = JsonNode.Parse(change);
                    if (report["Core"] is JsonObject core) core["Security"] = JsonNode.Parse(change);
                    File.WriteAllText(files[i], report.ToJsonString());
                }
            }, (_, model) =>
            {
                model.Page = "Device";
                AppHost.Settle();
                foreach (ReportItem item in model.Reports.ToList())
                {
                    model.Selected = item;
                    AppHost.Settle();
                }
            });
        }
    }

    /// <summary>A program with administrator rights must not write through a link that somebody put into the report folder.</summary>
    [Theory]
    [InlineData("PDF")]
    [InlineData("HTML")]
    [InlineData("Archive")]
    public void ReportsAreNotWrittenThroughALink(string name)
    {
        string root = Directory.CreateDirectory(Path.Combine(AppHost.Folder, $"link-{name}")).FullName;
        string outside = Directory.CreateDirectory(root + "-outside").FullName;
        using (Process link = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Path.Combine(root, name)}\" \"{outside}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!)
        {
            link.WaitForExit();
        }

        Assert.True(PathSecurity.IsSymlinkOrJunction(Path.Combine(root, name)));
        Assert.Throws<UnauthorizedAccessException>(() => ReportArchiveService.EnsureStructure(root));
        Assert.Empty(Directory.GetFileSystemEntries(outside));
        Directory.Delete(Path.Combine(root, name));
    }

    private void Use(Action<string> prepare, Action<string, MainViewModel> check)
    {
        string root = Path.Combine(AppHost.Folder, $"hostile-{Guid.NewGuid():N}");
        SampleReports.Create(root, "tr-TR");
        prepare(root);
        host.With(AppTheme.Light, "tr-TR", 1100, 800, window => check(root, window.Model), path: root);
    }

    private static void ChangeList(string root, Action<JsonArray> change)
    {
        string path = Path.Combine(root, "Reports_Index.json");
        JsonNode list = JsonNode.Parse(File.ReadAllText(path))!;
        change(list["Reports"]!.AsArray());
        File.WriteAllText(path, list.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }
}
