using System.Diagnostics;
using System.Security.Principal;
using ITDeviceReporting.DataCollection;

namespace ITDeviceReporting.App.Tests;

/// <summary>Computers of a domain: folders on a server and closed WMI. Real domains cannot be tested here (docs/TESTING_ENTERPRISE_SCENARIOS.md).</summary>
public class NetworkFolderTests
{
    [Fact]
    public void WindowsAnswersTheMembershipWithoutWmi()
    {
        (bool? joined, string name) = JoinNative.Read();
        Assert.NotNull(joined);
        Assert.NotEmpty(name);
    }

    [Fact]
    public void AServerThatDoesNotAnswerDoesNotStopTheProgram()
    {
        using var release = new ManualResetEventSlim();
        var clock = Stopwatch.StartNew();
        Assert.ThrowsAny<IOException>(() => NetworkFolder.AskInTime(() => release.Wait(TimeSpan.FromSeconds(30)), TimeSpan.FromMilliseconds(100)));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), clock.Elapsed.ToString());
        release.Set();
    }

    /// <summary>Documents, desktop and saved folder are often on one server; the start waits for it once, not for each of them.</summary>
    [Fact]
    public void AServerThatDidNotAnswerIsNotAskedAgainAtOnce()
    {
        int asked = 0;
        bool Slow()
        {
            asked++;
            Thread.Sleep(TimeSpan.FromSeconds(6));
            return true;
        }

        Assert.ThrowsAny<IOException>(() => NetworkFolder.Ask(@"\\192.0.2.20\home\Documents", Slow));
        var watch = Stopwatch.StartNew();
        Assert.ThrowsAny<IOException>(() => NetworkFolder.Ask(@"\\192.0.2.20\share\Reports", Slow));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"{watch.Elapsed}");
        Assert.Equal(1, asked);
        Assert.True(NetworkFolder.Ask(@"\\192.0.2.21\share", () => true));
    }

    [Fact]
    public void ThePersonOfThisSessionIsFound()
    {
        using WindowsIdentity process = WindowsIdentity.GetCurrent();
        Assert.Equal(process.User!.Value, SessionUser.FindSid(Environment.UserDomainName, Environment.UserName));
        Assert.All(SessionUser.ActiveSessions(), session => Assert.NotEmpty(session.Name));
    }

    /// <summary>Virtual desktops have nobody at the screen. The only person is named; between several nobody guesses.</summary>
    [Fact]
    public void APersonFromAfarIsNamedOnlyWhenThereIsOne()
    {
        (int, string, string) first = (901, "EXAMPLE", "demo.user"), second = (902, "EXAMPLE", "demo.other");
        Assert.Equal(("EXAMPLE", "demo.user"), SessionUser.PersonAtScreen([first]));
        Assert.Equal((string.Empty, string.Empty), SessionUser.PersonAtScreen([first, second]));
        Assert.Equal((string.Empty, string.Empty), SessionUser.PersonAtScreen([]));
    }

    [Fact]
    public void TheReasonOfAClosedFolderIsKept() =>
        Assert.Throws<UnauthorizedAccessException>(() => NetworkFolder.AskInTime<bool>(() => throw new UnauthorizedAccessException(), TimeSpan.FromSeconds(10)));

    [Theory]
    [InlineData(@"\\files.example.test\home\demo.user", true)]
    [InlineData("//files.example.test/home", true)]
    [InlineData(@"\\?\UNC\files.example.test\home", true)]
    [InlineData(@"\\?\C:\Reports", false)]
    [InlineData(@"C:\Reports", false)]
    [InlineData("Reports", false)]
    [InlineData("", false)]
    public void FoldersOnAServerAreRecognized(string path, bool expected) => Assert.Equal(expected, NetworkFolder.IsOnNetwork(path));

    [Theory]
    [InlineData(@"\\files.example.test\home", @"H:\IT Device Reporting\Reports", @"\\files.example.test\home\IT Device Reporting\Reports")]
    [InlineData(@"\\files.example.test\home\", @"H:\Reports", @"\\files.example.test\home\Reports")]
    [InlineData(@"\\files.example.test\home", @"H:\", @"\\files.example.test\home")]
    public void ADriveLetterBecomesThePathOnTheServer(string share, string path, string expected) => Assert.Equal(expected, NetworkFolder.Join(share, path));

    [Theory]
    [InlineData(@"C:\Reports")]
    [InlineData(@"\\files.example.test\Reports")]
    [InlineData("x")]
    public void OtherPathsStayAsTheyAre(string path) => Assert.Equal(path, NetworkFolder.WithoutDriveLetter(path));
}
