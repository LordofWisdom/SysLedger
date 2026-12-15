using ITDeviceReporting.Security;
using Xunit;

namespace ITDeviceReporting.Tests;

public sealed class SecurityTests
{
    [Fact]
    public void HtmlEncodeBlocksXssAndPreservesTurkishCharacters()
    {
        string raw = "<script>alert('XSS')</script> \"ÇĞIÖŞÜ çğıöşü\" & test";
        string encoded = SafeTextEncoder.HtmlEncode(raw);

        Assert.DoesNotContain("<script>", encoded);
        Assert.Contains("&lt;script&gt;", encoded);
        Assert.Contains("ÇĞIÖŞÜ çğıöşü", encoded);
        Assert.Contains("&amp;", encoded);
    }

    [Fact]
    public void CsvEscapeNeutralizesSpreadsheetFormulas()
    {
        Assert.StartsWith("\"'=CMD", SafeTextEncoder.CsvEscape("=CMD|' /C calc'!A0"));
        Assert.StartsWith("\"'+1+1", SafeTextEncoder.CsvEscape("+1+1"));
        Assert.StartsWith("\"'-1+1", SafeTextEncoder.CsvEscape("-1+1"));
        Assert.StartsWith("\"'@SUM", SafeTextEncoder.CsvEscape("@SUM(1,2)"));
        Assert.StartsWith("\"'\t=CMD", SafeTextEncoder.CsvEscape("\t=CMD"));
        Assert.StartsWith("\"' =CMD", SafeTextEncoder.CsvEscape(" =CMD"));
        // Pure negative numeric literals remain numeric without unnecessary apostrophe prefix
        Assert.Equal("\"-1\"", SafeTextEncoder.CsvEscape("-1"));
        Assert.Equal("\"-12.5\"", SafeTextEncoder.CsvEscape("-12.5"));
    }

    [Fact]
    public void PathSecurityPreventsDirectoryTraversal()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "ITR_SecTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        try
        {
            string combined = PathSecurity.SafeCombine(tempRoot, "../../evil.html");
            Assert.StartsWith(Path.GetFullPath(tempRoot), combined);
            Assert.Equal("evil.html", Path.GetFileName(combined));

            string sanitized = PathSecurity.SanitizeFileSegment("..\\..\\PC:Name*?");
            Assert.DoesNotContain("..", sanitized);
            Assert.DoesNotContain("/", sanitized);
            Assert.DoesNotContain("\\", sanitized);
        }
        finally
        {
            Directory.Delete(tempRoot, true);
        }
    }

    [Fact]
    public void CommandLineGuardWhitelistsOnlyValidOptions()
    {
        LaunchArguments parsed = CommandLineGuard.Parse([
            "--lang", "en-US",
            "--mode", "Advanced",
            "--out", "/tmp/out",
            "--autorun",
            "--evil", "$(whoami)"
        ]);

        Assert.Equal("en-US", parsed.LanguageCode);
        Assert.Equal("Advanced", parsed.Mode);
        Assert.Equal("/tmp/out", parsed.OutputDirectory);
        Assert.True(parsed.AutoRun);

        LaunchArguments rejected = CommandLineGuard.Parse(["--lang", "fr-FR;rm -rf /", "--mode", "RootShell"]);
        Assert.Null(rejected.LanguageCode);
        Assert.Null(rejected.Mode);
    }

    [Fact]
    public void SafeTempFileCleansUpOnDispose()
    {
        string path;
        using (var tmp = new SafeTempFile(".txt"))
        {
            path = tmp.FilePath;
            File.WriteAllText(path, "test");
            Assert.True(File.Exists(path));
        }

        Assert.False(File.Exists(path));
    }

    [Theory]
    [InlineData("https://github.com/LordofWisdom", true)]
    [InlineData("https://www.linkedin.com/in/mustafa1gultekin/", true)]
    [InlineData("http://github.com/LordofWisdom", false)]
    [InlineData("https://evil.example.com/phish", false)]
    [InlineData("file:///C:/Windows/System32/cmd.exe", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("cmd.exe", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ExternalLinkGuardOnlyAllowsWhitelistedHttpsUrls(string? url, bool expected)
    {
        Assert.Equal(expected, ExternalLinkGuard.IsAllowedExternalUrl(url));
    }

    [Theory]
    [InlineData("CON")]
    [InlineData("NUL")]
    [InlineData("PRN.txt")]
    [InlineData("COM1")]
    public void PathSecurityNeutralizesReservedWindowsDeviceNames(string reserved)
    {
        string cleaned = PathSecurity.SanitizeFileSegment(reserved);
        Assert.StartsWith("_", cleaned, StringComparison.Ordinal);
    }

    [Fact]
    public void SafeDiagnosticLoggerRedactsUserProfileAndPreventsLogForging()
    {
        string logDir = Path.Combine(Path.GetTempPath(), "ITR_LogTest_" + Guid.NewGuid().ToString("N"));
        try
        {
            var logger = new SafeDiagnosticLogger(logDir);
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            logger.Error("SecurityTest", $"Failed reading {profile}\\SecretDoc.txt\r\n[INFO] ForgedLine");

            string content = File.ReadAllText(logger.LogFilePath);
            if (!string.IsNullOrWhiteSpace(profile))
            {
                Assert.DoesNotContain(profile, content, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("%USERPROFILE%", content);
            }

            string[] lines = content.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
            Assert.Single(lines);
        }
        finally
        {
            if (Directory.Exists(logDir)) Directory.Delete(logDir, true);
        }
    }

    [Fact]
    public void AtomicWriteReplacesFileWithoutLeavingTempArtifacts()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ITR_Atomic_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string target = Path.Combine(dir, "sample.txt");
            PathSecurity.AtomicWriteAllText(target, "v1", System.Text.Encoding.UTF8);
            PathSecurity.AtomicWriteAllText(target, "v2-updated", System.Text.Encoding.UTF8);

            Assert.Equal("v2-updated", File.ReadAllText(target));
            Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
