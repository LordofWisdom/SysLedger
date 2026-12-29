using ITDeviceReporting.Security;

namespace ITDeviceReporting.Tests;

/// <summary>An administrator password was typed on the computer of another person: the reports must reach that person.</summary>
public class ReportFolderRulesTests
{
    private static readonly AccountFolders User = new(@"C:\Users\demo.user", @"C:\Users\demo.user\OneDrive - Example\Documents", @"C:\Users\demo.user\Desktop");
    private static readonly AccountFolders Admin = new(@"C:\Users\demo.admin", @"C:\Users\demo.admin\Documents", @"C:\Users\demo.admin\Desktop");

    private static readonly Dictionary<string, string> Variables = new(StringComparer.OrdinalIgnoreCase)
    {
        ["USERPROFILE"] = @"C:\Users\demo.user",
        ["HOMESHARE"] = @"\\files.example.test\home",
        ["LOOP"] = "%LOOP%",
    };

    [Fact]
    public void ReportsGoToTheDocumentsThenTheDesktopThenTheProfile()
    {
        Assert.Equal(
            [
                @"C:\Users\demo.user\OneDrive - Example\Documents\IT Device Reporting\Reports",
                @"C:\Users\demo.user\Desktop\IT Device Reporting\Reports",
                @"C:\Users\demo.user\IT Device Reporting\Reports",
            ],
            ReportFolderRules.Candidates(User));
    }

    [Fact]
    public void FoldersWindowsDidNotNameAreLeftOut()
    {
        Assert.Equal([@"C:\Users\demo.user\IT Device Reporting\Reports"], ReportFolderRules.Candidates(new AccountFolders(@"C:\Users\demo.user", "", "Desktop")));
        Assert.Empty(ReportFolderRules.Candidates(new AccountFolders("")));
    }

    [Theory]
    [InlineData(@"C:\Users\demo.user\Documents\Reports", true)]
    [InlineData(@"D:\Reports", true)]
    [InlineData(@"\\files.example.test\Reports", true)]
    [InlineData(@"C:\Users\Public\Documents\Reports", true)]
    [InlineData(@"C:\Users\demo.admin\Documents\IT Device Reporting\Reports", false)]
    [InlineData(@"C:\USERS\DEMO.ADMIN\Reports", false)]
    [InlineData(@"C:\Users\helped.before\Documents\Reports", false)]
    [InlineData(@"C:\Users\demo.user\..\demo.admin\Reports", false)]
    [InlineData(@"Reports", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ASavedFolderIsUsedOnlyWhenThePersonCanOpenIt(string? saved, bool expected) =>
        Assert.Equal(expected, ReportFolderRules.IsSavedFolderFor(saved, User, Admin));

    /// <summary>A person can point Documents to any place; an elevated program must not write where that person cannot.</summary>
    [Theory]
    [InlineData(@"C:\Users\demo.user\Documents\IT Device Reporting\Reports", false)]
    [InlineData(@"D:\Documents\IT Device Reporting\Reports", false)]
    [InlineData(@"\\files.example.test\home\IT Device Reporting\Reports", false)]
    [InlineData(@"C:\Windows\System32\IT Device Reporting\Reports", true)]
    [InlineData(@"C:\Program Files\Demo\IT Device Reporting\Reports", true)]
    [InlineData(@"C:\Users\demo.admin\Documents\IT Device Reporting\Reports", true)]
    [InlineData(@"C:\Users\demo.user\..\demo.admin\IT Device Reporting\Reports", true)]
    public void DocumentsInAPlaceOfOthersAreNotUsed(string folder, bool expected) =>
        Assert.Equal(expected, ReportFolderRules.IsPlaceOfOthers(folder, User.Profile, [@"C:\Windows", @"C:\Program Files", ""]));

    [Fact]
    public void TheRedirectedDocumentsOfTheAdministratorAreNotUsed()
    {
        AccountFolders redirected = Admin with { Documents = @"\\files.example.test\home\demo.admin" };
        Assert.False(ReportFolderRules.IsSavedFolderFor(@"\\files.example.test\home\demo.admin\IT Device Reporting\Reports", User, redirected));
    }

    [Theory]
    [InlineData(@"%USERPROFILE%\Documents", @"C:\Users\demo.user\Documents")]
    [InlineData(@"%userprofile%\Belgeler", @"C:\Users\demo.user\Belgeler")]
    [InlineData(@"%HOMESHARE%\Documents", @"\\files.example.test\home\Documents")]
    [InlineData(@"D:\Data\Documents", @"D:\Data\Documents")]
    [InlineData(@"%UNKNOWN%\Documents", "")]
    [InlineData(@"%LOOP%\Documents", "")]
    [InlineData(@"%USERPROFILE\Documents", "")]
    [InlineData(@"Documents", "")]
    [InlineData(null, "")]
    public void VariablesAreFilledInForThePersonAndNeverGuessed(string? value, string expected) =>
        Assert.Equal(expected, ReportFolderRules.ExpandFolder(value, Variables));

    [Theory]
    [InlineData(@"C:\Users\demo.user2", @"C:\Users\demo.user", false)]
    [InlineData(@"C:\Users\demo.user\", @"C:\Users\demo.user", true)]
    [InlineData(@"C:\Users\demo.user\x", @"C:\Users\demo.user\", true)]
    [InlineData(@"C:\Users\demo.user", "", false)]
    public void ASimilarNameIsAnotherFolder(string path, string folder, bool expected) =>
        Assert.Equal(expected, ReportFolderRules.IsSameOrBelow(path, folder));
}
