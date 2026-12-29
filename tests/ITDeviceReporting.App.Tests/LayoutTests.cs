using System.Windows;
using System.Windows.Media;
using ITDeviceReporting.App;
using ITDeviceReporting.App.ViewModels;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.App.Tests;

/// <summary>Every page in both themes, both languages and three widths. The host also fails on every binding error.</summary>
[Collection(AppHost.Name)]
public sealed class LayoutTests(AppHost host)
{
    public static TheoryData<string, string, double> Windows()
    {
        var data = new TheoryData<string, string, double>();
        foreach (string theme in (string[])["Light", "Dark"])
        {
            foreach (string language in (string[])["tr-TR", "en-US"])
            {
                foreach (double width in (double[])[640, 800, 1000, 1120, 1440, 1920]) data.Add(theme, language, width);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Windows))]
    public void NothingIsCutNamelessOrOutside(string theme, string language, double width)
    {
        var problems = new List<string>();
        host.With(Enum.Parse<AppTheme>(theme), language, width, 800, window =>
        {
            MainViewModel model = window.Model;
            Look("home");
            foreach (System.Windows.Controls.Expander fold in Screen.Visible((FrameworkElement)window.Content).OfType<System.Windows.Controls.Expander>().ToList()) fold.IsExpanded = true;
            AppHost.Settle();
            foreach (System.Windows.Controls.Expander fold in Screen.Visible((FrameworkElement)window.Content).OfType<System.Windows.Controls.Expander>().ToList()) fold.IsExpanded = true;
            Look("options");
            model.PretendToRun(62);
            Look("running");
            model.PretendToRun(null);
            model.ShowResult(SampleReports.Result(model, language));
            Look("result");
            model.Page = "Device";
            Look("device");
            model.Page = "Reports";
            Look("reports");
            model.Reports[0].IsChecked = true;
            model.Reports[1].IsChecked = true;
            Look("two checked");
            model.Search = "zzz";
            Look("nothing found");

            void Look(string state)
            {
                AppHost.Settle();
                var content = (FrameworkElement)window.Content;
                problems.AddRange(Screen.Problems(content, content.ActualWidth).Select(p => $"{state}: {p}"));
            }
        });
        Assert.True(problems.Count == 0, $"{problems.Count}{Environment.NewLine}" + string.Join(Environment.NewLine, problems.Take(40)));
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("en-US")]
    public void AnEmptyArchiveInvitesToTheFirstReport(string language) => host.With(AppTheme.Light, language, 1000, 800, window =>
    {
        var content = (FrameworkElement)window.Content;
        foreach (string page in (string[])["Home", "Device", "Reports"])
        {
            window.Model.Page = page;
            AppHost.Settle();
            Assert.Empty(Screen.Problems(content, content.ActualWidth));
        }

        Assert.Contains(Screen.Visible(content).OfType<System.Windows.Controls.TextBlock>(), t => t.Text == window.Model.EmptyTitle);
        window.Model.EmptyCommand.Execute(null);
        Assert.Equal("Home", window.Model.Page);
    }, "empty");

    [Theory]
    [InlineData("Light", "tr-TR")]
    [InlineData("Light", "en-US")]
    [InlineData("Dark", "tr-TR")]
    [InlineData("Dark", "en-US")]
    public void NothingIsCutInTheOtherWindows(string theme, string language)
    {
        var problems = new List<string>();
        foreach (string name in OtherWindows.Names)
        {
            host.WithOther(Enum.Parse<AppTheme>(theme), language, name, window =>
            {
                if (window is HandoverFormWindow form) form.ManualItems.Add(new ManualItemRow());
                AppHost.Settle();
                Assert.Equal(((FontFamily)System.Windows.Application.Current.FindResource("BodyFont")).Source, window.FontFamily.Source);
                problems.AddRange(Screen.Problems((Visual)VisualTreeHelper.GetChild(window, 0), window.ActualWidth).Select(p => $"{name}: {p}"));
            });
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(40)));
    }
}
