using System.Diagnostics;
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
        Assert.Throws<IOException>(() => NetworkFolder.AskInTime(() => release.Wait(TimeSpan.FromSeconds(30)), TimeSpan.FromMilliseconds(100)));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), clock.Elapsed.ToString());
        release.Set();
    }

    [Fact]
    public void TheReasonOfAClosedFolderIsKept() =>
        Assert.Throws<UnauthorizedAccessException>(() => NetworkFolder.AskInTime<bool>(() => throw new UnauthorizedAccessException(), TimeSpan.FromSeconds(10)));

    [Theory]
    [InlineData(@"\\files.example.test\home\demo.user", true)]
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
