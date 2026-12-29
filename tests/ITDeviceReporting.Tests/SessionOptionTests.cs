using ITDeviceReporting.Core.Services;

namespace ITDeviceReporting.Tests;

/// <summary>Start arguments such as --mask must also count when the program opens its window, without changing the saved settings.</summary>
public sealed class SessionOptionTests
{
    [Theory]
    [InlineData(null, false, false)]
    [InlineData(null, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    public void TheStartArgumentCountsBeforeTheSavedSetting(bool? argument, bool saved, bool expected) =>
        Assert.Equal(expected, new SessionOption(argument).Current(saved));

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AnUnchangedOptionLeavesTheSavedSettingAlone(bool argument, bool saved)
    {
        var option = new SessionOption(argument);

        // The home screen and the settings window hand over every option, also those nobody touched.
        Assert.Equal(saved, option.Choose(saved, chosen: argument));
        Assert.Equal(argument, option.Current(saved));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void AChangedOptionIsSavedAndEndsTheStartArgument(bool argument, bool saved)
    {
        var option = new SessionOption(argument);

        bool nowSaved = option.Choose(saved, chosen: !argument);
        Assert.Equal(!argument, nowSaved);
        Assert.Equal(!argument, option.Current(nowSaved));

        nowSaved = option.Choose(nowSaved, chosen: argument);
        Assert.Equal(argument, nowSaved);
        Assert.Equal(argument, option.Current(nowSaved));
    }

    /// <summary>The window ignored --mask because it read the saved setting directly.</summary>
    [Theory]
    [InlineData("ViewModels/MainViewModel.cs")]
    [InlineData("ViewModels/MainViewModel.Reports.cs")]
    public void TheWindowReadsTheCurrentValueOfAnOption(string file)
    {
        string code = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "src", "Application", file));

        foreach (string saved in new[] { "MaskSensitiveData", "IncludeInstalledSoftware", "IncludeDocx", "EnableNetworkProbe" })
        {
            Assert.DoesNotMatch($@"_prefs\.{saved}\b", code);
        }
    }

    private static string FindRepositoryRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SysLedger.sln"))) return dir.FullName;
        }

        throw new DirectoryNotFoundException("SysLedger.sln");
    }
}
