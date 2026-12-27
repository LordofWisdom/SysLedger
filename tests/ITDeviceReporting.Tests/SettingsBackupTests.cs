using ITDeviceReporting.Security;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>Going back to an earlier version must also bring its settings back (docs/ROLLBACK.md).</summary>
public sealed class SettingsBackupTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("sysledger-settings-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void CopiesTheSettingsOncePerVersion()
    {
        Write("old");
        Assert.True(SettingsBackup.Create(_root, "0.9.6"));
        Write("new");
        Assert.False(SettingsBackup.Create(_root, "0.9.6"));

        Assert.Equal("old", File.ReadAllText(Path.Combine(SettingsBackup.Folder(_root), "before-0.9.6", "preferences.json")));
    }

    [Fact]
    public void NothingIsCreatedOnANewInstallation()
    {
        Assert.False(SettingsBackup.Create(_root, "0.9.6"));
        Assert.False(Directory.Exists(SettingsBackup.Folder(_root)));
    }

    [Fact]
    public void ACopyThatWasCutOffIsMadeAgain()
    {
        string unfinished = Path.Combine(SettingsBackup.Folder(_root), "before-0.9.6.tmp");
        Directory.CreateDirectory(unfinished);
        File.WriteAllText(Path.Combine(unfinished, "preferences.json"), "{");
        Write("old");

        Assert.True(SettingsBackup.Create(_root, "0.9.6"));
        Assert.False(Directory.Exists(unfinished));
        Assert.Equal("old", File.ReadAllText(Path.Combine(SettingsBackup.Folder(_root), "before-0.9.6", "preferences.json")));
    }

    [Fact]
    public void OnlyTheNewestCopiesAreKept()
    {
        Write("x");
        for (int i = 1; i <= 5; i++)
        {
            SettingsBackup.Create(_root, $"1.0.{i}");
            Directory.SetCreationTimeUtc(Path.Combine(SettingsBackup.Folder(_root), $"before-1.0.{i}"), new DateTime(2026, 1, i, 0, 0, 0, DateTimeKind.Utc));
        }

        Assert.Equal(["before-1.0.3", "before-1.0.4", "before-1.0.5"], Names());
    }

    [Fact]
    public void ClearingRemovesEveryCopyButNoOtherFolder()
    {
        Write("x");
        SettingsBackup.Create(_root, "0.9.6");
        Directory.CreateDirectory(Path.Combine(SettingsBackup.Folder(_root), "mine"));

        SettingsBackup.DeleteAll(_root);

        Assert.Equal(["mine"], Names());
    }

    private IEnumerable<string> Names() => Directory.EnumerateDirectories(SettingsBackup.Folder(_root)).Select(d => Path.GetFileName(d)).Order();

    private void Write(string text) => File.WriteAllText(Path.Combine(_root, "preferences.json"), text);
}
