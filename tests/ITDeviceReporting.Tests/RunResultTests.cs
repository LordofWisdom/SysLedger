using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Security;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>The result file of runs without a window (--result) and arguments that are not understood.</summary>
public sealed class RunResultTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("sysledger-result-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void ReportResultMatchesTheSchemaAndHasRelativePathsOnly()
    {
        FullDeviceReport report = HandoverTestKit.CreateReport();
        string pdf = Path.Combine(_folder, "PDF", "report.pdf");
        Directory.CreateDirectory(Path.GetDirectoryName(pdf)!);
        File.WriteAllText(pdf, "x");
        report.Files = new ReportOutputFiles { ReportId = "id", OutputDirectory = _folder, PdfPath = pdf, HtmlPath = Path.Combine(_folder, "missing.html") };

        RunResult result = RunResult.ForReport(report, ["--mode"]);

        Assert.Equal(new RunResultFile("PDF", "PDF/report.pdf"), Assert.Single(result.Files));
        Assert.DoesNotContain(report.ComputerName, result.ToJson(), StringComparison.Ordinal);
        Assert.DoesNotContain(Path.GetFileName(_folder), result.ToJson(), StringComparison.Ordinal);
        SchemaContractTests.AssertValid(SchemaPath, result.ToJson());
    }

    [Fact]
    public void FailureNamesTheKindButNotTheMessage()
    {
        string json = RunResult.Failed("report", new IOException(@"C:\Users\Demo User\x"), []).ToJson();

        Assert.Contains("IOException", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Demo User", json, StringComparison.Ordinal);
        Assert.Contains("\"ExitCode\": 1", json, StringComparison.Ordinal);
        SchemaContractTests.AssertValid(SchemaPath, json);
    }

    [Fact]
    public void AnotherFileIsNeverReplaced()
    {
        string other = Path.Combine(_folder, "package.json");
        File.WriteAllText(other, "{\"name\":\"other\"}");

        Assert.Throws<IOException>(() => RunResult.ValidatePath(other));
        Assert.Throws<ArgumentException>(() => RunResult.ValidatePath(Path.Combine(_folder, "result.txt")));
        Assert.Equal("{\"name\":\"other\"}", File.ReadAllText(other));
    }

    [Fact]
    public void AnEarlierResultIsReplaced()
    {
        string path = RunResult.ValidatePath(Path.Combine(_folder, "result.json"));
        RunResult.Failed("report", new IOException(), []).Write(path);

        new RunResult { Succeeded = true }.Write(RunResult.ValidatePath(path));

        Assert.Contains("\"ExitCode\": 0", File.ReadAllText(path), StringComparison.Ordinal);
    }

    [Fact]
    public void ArgumentsThatAreNotUnderstoodAreNamedWithoutTheirValues()
    {
        LaunchArguments launch = CommandLineGuard.Parse(["--silent", "--mode", "Advnced", "--fast", @"C:\Users\Demo User", "--result", "r.json"]);

        Assert.Equal(["--mode", "--fast", "(value)"], launch.IgnoredArguments);
        Assert.Equal("r.json", launch.ResultFile);
        Assert.Null(launch.Mode);
        Assert.True(launch.Silent);
    }

    [Fact]
    public void ArgumentsOfTheElevatedRestartAreAllUnderstood()
    {
        IReadOnlyList<string> arguments = CommandLineGuard.BuildSafeArgumentList("en-US", "Advanced", _folder, autoRun: true, includeInstalledSoftware: true, includeDocx: true, maskSensitiveData: true, enableNetworkProbe: false);

        Assert.Empty(CommandLineGuard.Parse([.. arguments]).IgnoredArguments);
    }

    private static string SchemaPath => Path.Combine(SchemaContractTests.FindRepoRoot(), "docs", "schema", "run-result.v1.json");
}
