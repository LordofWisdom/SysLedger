using System.Windows;
using System.Windows.Controls;
using ITDeviceReporting.App;
using ITDeviceReporting.App.ViewModels;

namespace ITDeviceReporting.App.Tests;

/// <summary>
/// Takes pictures of all pages and windows for a look at them. Only with the variable SYSLEDGER_PICTURES (a folder);
/// SYSLEDGER_PICTURES_SHOTS chooses among wide, dark, medium, narrow, contrast, windows and empty; reports leaves
/// the synthetic reports there, for pictures of the real program.
/// </summary>
[Collection(AppHost.Name)]
public sealed class PictureTests(AppHost host)
{
    [Fact]
    public void TakePictures()
    {
        if (Environment.GetEnvironmentVariable("SYSLEDGER_PICTURES") is not { Length: > 0 } folder) return;
        string[] shots = (Environment.GetEnvironmentVariable("SYSLEDGER_PICTURES_SHOTS") ?? "wide,dark").Split(',');
        if (shots.Contains("wide")) Take(AppTheme.Light, "tr-TR", 1280, 820, folder, "wide");
        if (shots.Contains("dark")) Take(AppTheme.Dark, "en-US", 1280, 820, folder, "dark");
        if (shots.Contains("medium")) Take(AppTheme.Light, "en-US", 1000, 760, folder, "medium");
        if (shots.Contains("narrow")) Take(AppTheme.Light, "tr-TR", 660, 820, folder, "narrow");
        if (shots.Contains("contrast"))
        {
            ThemeManager.HighContrastOverride = true;
            try { Take(AppTheme.Light, "tr-TR", 1280, 820, folder, "contrast"); }
            finally { ThemeManager.HighContrastOverride = null; }
        }

        if (shots.Contains("windows"))
        {
            foreach (string name in OtherWindows.Names)
            {
                foreach (AppTheme theme in (AppTheme[])[AppTheme.Light, AppTheme.Dark])
                {
                    host.WithOther(theme, theme == AppTheme.Dark ? "en-US" : "tr-TR", name, window => AppHost.Save((FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(window, 0), Path.Combine(folder, "w", $"{theme}-{name}.png")));
                }
            }
        }

        if (shots.Contains("reports"))
        {
            foreach (string language in (string[])["tr-TR", "en-US"]) SampleReports.Create(Path.Combine(folder, "reports", language), language);
        }

        if (shots.Contains("empty"))
        {
            host.With(AppTheme.Light, "tr-TR", 1280, 820, window =>
            {
                foreach (string page in (string[])["Home", "Device", "Reports"])
                {
                    window.Model.Page = page;
                    Shot(window, folder, $"empty-{page}");
                }
            }, "empty");
        }
    }

    private void Take(AppTheme theme, string language, double width, double height, string folder, string name) => host.With(theme, language, width, height, window =>
    {
        MainViewModel model = window.Model;
        Shot(window, folder, $"{name}-1-home");
        Expander extras = Screen.Visible((FrameworkElement)window.Content).OfType<Expander>().First();
        extras.IsExpanded = true;
        Shot(window, folder, $"{name}-2-extras");
        extras.IsExpanded = false;
        model.PretendToRun(62);
        Shot(window, folder, $"{name}-3-running");
        model.PretendToRun(null);
        model.ShowResult(SampleReports.Result(model, language));
        Shot(window, folder, $"{name}-4-result");
        model.Page = "Device";
        Shot(window, folder, $"{name}-5-device");
        model.Page = "Reports";
        Shot(window, folder, $"{name}-6-reports");
        model.Reports[0].IsChecked = model.Reports[1].IsChecked = true;
        Shot(window, folder, $"{name}-7-checked");
    });

    private static void Shot(MainWindow window, string folder, string name)
    {
        AppHost.Settle();
        AppHost.Save((FrameworkElement)window.Content, Path.Combine(folder, name + ".png"));
    }
}
