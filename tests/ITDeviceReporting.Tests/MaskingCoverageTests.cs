using System.Collections;
using System.IO.Compression;
using System.Reflection;
using ITDeviceReporting.Core.Interfaces;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>
/// SL-001: masked reports must not leak organization identifiers (computer name, domain, Entra tenant,
/// account prefixes) in report content, output file names or the structured archive index.
/// All values are synthetic.
/// </summary>
public sealed class MaskingCoverageTests
{
    private const string HostName = "CORP-LT-07";
    private const string DomainName = "corp.example.local";
    private const string TenantName = "Example Holding";
    private const string DomainUser = @"CORP\demo.user";
    private const string LocalUser = HostName + @"\localadmin";

    private static readonly byte[] FixedKey = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
    private static readonly byte[] OtherKey = Enumerable.Range(101, 32).Select(i => (byte)i).ToArray();

    private static readonly string[] Secrets = [HostName, DomainName, TenantName, "demo.user", "localadmin"];

    private static CoreInventoryData CreateCore()
    {
        var core = new CoreInventoryData
        {
            ComputerName = HostName,
            ActiveUser = DomainUser,
            Manufacturer = "Dell Inc.",
            Model = "Latitude 7440",
            SerialNumber = "PF4X9012-DEMO",
            CpuName = "Intel Core i7-1365U",
            OsCaption = "Windows 11 Pro",
        };
        core.Security.JoinStatusText = $"Active Directory Domain ({DomainName}) | Entra ID Hybrid";
        core.Security.WorkplaceTenantName = TenantName;
        return core;
    }

    private static FullDeviceReport CreateReport() => new()
    {
        Mode = ReportMode.Standard,
        LanguageCode = "en-US",
        GeneratedAt = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero),
        ComputerName = HostName,
        TargetUser = LocalUser,
        Core = CreateCore(),
    };

    private sealed class CoreCollector : ICoreInventoryCollector
    {
        public Task<CoreInventoryData> CollectAsync(ReportOptions options, ILocalizer loc, IList<CollectionWarning> warnings, CancellationToken ct)
        {
            warnings.Add(new CollectionWarning { Reason = $"Query on {HostName} for {DomainUser} in {DomainName} was slow" });
            return Task.FromResult(CreateCore());
        }
    }

    private sealed class PeripheralCollector : IPeripheralCollector
    {
        public Task<PeripheralInventoryData> CollectAsync(ReportOptions options, ILocalizer loc, IList<CollectionWarning> warnings, CancellationToken ct) =>
            Task.FromResult(new PeripheralInventoryData());
    }

    private sealed class TelemetryCollector : IHealthTelemetryCollector
    {
        public Task<HealthTelemetryData> CollectAsync(CoreInventoryData core, ReportOptions options, ILocalizer loc, IList<CollectionWarning> warnings, CancellationToken ct) =>
            Task.FromResult(new HealthTelemetryData());
    }

    private static ReportOrchestrator CreateOrchestrator() => new(
        new CoreCollector(),
        new PeripheralCollector(),
        new TelemetryCollector(),
        new HealthEvaluator(),
        new HtmlReportGenerator(),
        new DocxReportGenerator(),
        new CsvReportGenerator(),
        jsonGenerator: new JsonReportGenerator());

    private static ReportOptions CreateOptions(string outDir, bool mask, ReportMode mode = ReportMode.Advanced) => new()
    {
        LanguageCode = "en-US",
        Mode = mode,
        OutputDirectory = outDir,
        IsAdministrator = true,
        ComputerName = HostName,
        TargetUser = LocalUser,
        UseStructuredArchive = true,
        MaskSensitiveData = mask,
        MaskAliasKey = FixedKey,
    };

    private static void AssertNoSecrets(string text, string where)
    {
        foreach (string secret in Secrets)
        {
            Assert.False(
                text.Contains(secret, StringComparison.OrdinalIgnoreCase),
                $"'{secret}' leaked in {where}");
        }
    }

    private static string ReadDocxText(string path)
    {
        using ZipArchive zip = ZipFile.OpenRead(path);
        var sb = new System.Text.StringBuilder();
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            using var sr = new StreamReader(entry.Open());
            sb.Append(sr.ReadToEnd());
        }

        return sb.ToString();
    }

    [Theory]
    [InlineData(ReportMode.Standard)]
    [InlineData(ReportMode.Advanced)]
    [InlineData(ReportMode.OnePageSummary)]
    public async Task MaskedRunLeaksNoIdentifiersInContentFileNamesOrIndex(ReportMode mode)
    {
        string outDir = Path.Combine(Path.GetTempPath(), "ITR_Mask_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outDir);
        try
        {
            FullDeviceReport report = await CreateOrchestrator().RunAsync(CreateOptions(outDir, mask: true, mode), new JsonLocalizer("en-US"));

            Assert.True(report.IsMasked);
            Assert.Matches("^HOST-[0-9A-F]{6}$", report.ComputerName);

            string[] files = Directory.GetFiles(outDir, "*", SearchOption.AllDirectories);
            Assert.NotEmpty(files);
            foreach (string file in files)
            {
                string relative = Path.GetRelativePath(outDir, file);
                AssertNoSecrets(relative, "file name " + relative);

                string content = Path.GetExtension(file).Equals(".docx", StringComparison.OrdinalIgnoreCase)
                    ? ReadDocxText(file)
                    : await File.ReadAllTextAsync(file);
                AssertNoSecrets(content, "content of " + relative);
            }

            Assert.Contains(files, f => Path.GetFileName(f).Equals("Reports_Index.json", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(files, f => Path.GetFileName(f).Contains(report.ComputerName, StringComparison.Ordinal));
        }
        finally
        {
            try { Directory.Delete(outDir, true); } catch { /* best effort */ }
        }
    }

    [Fact]
    public void MaskedObjectHasNoIdentifierInAnyStringField()
    {
        // PDF text cannot be extracted in tests; the PDF generator renders only these model fields.
        FullDeviceReport report = CreateReport();
        report.Warnings.Add(new CollectionWarning { Reason = $"{HostName} / {DomainUser} / {DomainName}" });
        SensitiveDataMasker.Apply(report, FixedKey);

        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var leaks = new List<string>();
        Walk(report, "report", visited, leaks);
        Assert.Empty(leaks);
    }

    private static void Walk(object? node, string path, HashSet<object> visited, List<string> leaks)
    {
        if (node is null) return;
        if (node is string s)
        {
            foreach (string secret in Secrets)
            {
                if (s.Contains(secret, StringComparison.OrdinalIgnoreCase)) leaks.Add($"{path} = {s}");
            }

            return;
        }

        Type t = node.GetType();
        if (t.IsPrimitive || t.IsEnum || node is DateTimeOffset or DateTime or TimeSpan or decimal or Guid) return;
        if (!visited.Add(node)) return;

        if (node is IEnumerable seq)
        {
            int i = 0;
            foreach (object? item in seq) Walk(item, $"{path}[{i++}]", visited, leaks);
            return;
        }

        foreach (PropertyInfo p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.GetIndexParameters().Length > 0 || !p.CanRead) continue;
            Walk(p.GetValue(node), $"{path}.{p.Name}", visited, leaks);
        }
    }

    [Fact]
    public void AliasIsDeterministicPerKeyAndChangesWithKey()
    {
        FullDeviceReport a = CreateReport();
        FullDeviceReport b = CreateReport();
        FullDeviceReport c = CreateReport();
        SensitiveDataMasker.Apply(a, FixedKey);
        SensitiveDataMasker.Apply(b, FixedKey);
        SensitiveDataMasker.Apply(c, OtherKey);

        Assert.Matches("^HOST-[0-9A-F]{6}$", a.ComputerName);
        Assert.Equal(a.ComputerName, b.ComputerName);
        Assert.Equal(a.ComputerName, a.Core.ComputerName);
        Assert.NotEqual(a.ComputerName, c.ComputerName);
    }

    [Fact]
    public void AccountPrefixesAreMasked()
    {
        FullDeviceReport report = CreateReport();
        SensitiveDataMasker.Apply(report, FixedKey);

        Assert.Equal(@"***\***", report.Core.ActiveUser);
        Assert.Equal(@"***\***", report.TargetUser);
        Assert.Equal(SensitiveDataMasker.MaskedToken, report.Core.Security.WorkplaceTenantName);
        Assert.DoesNotContain(DomainName, report.Core.Security.JoinStatusText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Entra ID Hybrid", report.Core.Security.JoinStatusText);
    }

    [Fact]
    public void ShortHostNameIsReplacedAsWholeValueButNotInsideOtherWords()
    {
        FullDeviceReport report = CreateReport();
        report.ComputerName = "PC";
        report.Core.ComputerName = "PC";
        report.Core.OsCaption = "Windows 11 Pro for PC";
        SensitiveDataMasker.Apply(report, FixedKey);

        Assert.Matches("^HOST-[0-9A-F]{6}$", report.ComputerName);
        Assert.Equal("Windows 11 Pro for PC", report.Core.OsCaption);
    }

    [Fact]
    public void HostNameInsideLongerWordIsNotReplaced()
    {
        FullDeviceReport report = CreateReport();
        report.Core.Model = "Latitude 7440 " + HostName + "X";
        SensitiveDataMasker.Apply(report, FixedKey);

        // Token boundaries only match whole identifiers, so a different identifier that merely starts with
        // the host name is left as-is instead of being partially rewritten.
        Assert.Equal("Latitude 7440 " + HostName + "X", report.Core.Model);
        Assert.Equal("Intel Core i7-1365U", report.Core.CpuName);
    }

    [Fact]
    public void AliasKeyStoreCreatesOnceAndReusesKey()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ITR_Key_" + Guid.NewGuid().ToString("N"));
        try
        {
            byte[] first = ITDeviceReporting.Security.MaskAliasKeyStore.GetOrCreate(dir);
            byte[] second = ITDeviceReporting.Security.MaskAliasKeyStore.GetOrCreate(dir);
            Assert.Equal(32, first.Length);
            Assert.Equal(first, second);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { /* best effort */ }
        }
    }

    [Fact]
    public async Task UnmaskedRunKeepsRealIdentifiers()
    {
        string outDir = Path.Combine(Path.GetTempPath(), "ITR_NoMask_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outDir);
        try
        {
            FullDeviceReport report = await CreateOrchestrator().RunAsync(CreateOptions(outDir, mask: false), new JsonLocalizer("en-US"));

            Assert.False(report.IsMasked);
            Assert.Equal(HostName, report.ComputerName);
            Assert.Equal(DomainUser, report.Core.ActiveUser);
            Assert.Equal(TenantName, report.Core.Security.WorkplaceTenantName);
            string html = await File.ReadAllTextAsync(report.Files.HtmlPath);
            Assert.Contains(HostName, html);
            Assert.Contains(HostName, Path.GetFileName(report.Files.HtmlPath));
        }
        finally
        {
            try { Directory.Delete(outDir, true); } catch { /* best effort */ }
        }
    }
}
