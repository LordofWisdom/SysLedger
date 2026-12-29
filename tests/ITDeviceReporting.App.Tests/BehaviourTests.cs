using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ITDeviceReporting.App;
using ITDeviceReporting.App.Controls;
using ITDeviceReporting.App.ViewModels;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.DataCollection;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.App.Tests;

/// <summary>What the window does: the list, the search, the selection, the kinds of report and the states.</summary>
[Collection(AppHost.Name)]
public sealed class BehaviourTests(AppHost host)
{
    [Fact]
    public void SearchAndFilterWorkTogether() => Use(model =>
    {
        Assert.Equal(7, model.Reports.Count);
        Assert.Equal("7 2 3 2", string.Join(' ', model.Filters.Select(f => f.Count)));
        model.Search = "lt-11";
        Assert.Equal(2, model.Reports.Count);
        model.Filters.Single(f => f.Mode == ReportMode.Standard).IsChosen = true;
        Assert.Equal("CORP-LT-11", Assert.Single(model.Reports).Device);
        model.Search = "nothing";
        Assert.False(model.HasMatches);
        Assert.Null(model.Selected);
        model.EmptyCommand.Execute(null);
        Assert.Equal(7, model.Reports.Count);
        Assert.Empty(model.Search);
    });

    [Fact]
    public void NewestReportIsFirstAndSelected() => Use(model =>
    {
        Assert.Equal(model.Reports.OrderByDescending(r => r.Entry.CreatedAt), model.Reports);
        Assert.Same(model.Reports[0], model.Selected);
        Assert.Equal("CORP-LT-07", model.ThisDevice?.Name);
        Assert.Equal(5, model.Recent.Count);
        Assert.Equal([true, true, true, false, true], model.Recent.Select(r => r.StartsDay));
    });

    [Fact]
    public void ChecksSurviveSearchAndCanCompareTwo() => Use(model =>
    {
        model.Reports[0].IsChecked = true;
        Assert.False(model.CanCompareChecked);
        model.Reports[1].IsChecked = true;
        Assert.True(model.CanCompareChecked);
        model.Search = "zzz";
        model.Search = string.Empty;
        Assert.Equal(2, model.CheckedCount);
        model.CheckAllCommand.Execute(null);
        Assert.True(model.AllChecked);
        model.CheckAllCommand.Execute(null);
        Assert.Equal(0, model.CheckedCount);
    });

    [Fact]
    public void StatesFollowTheReport() => Use(model =>
    {
        Assert.Equal("Idle", model.State);
        model.PretendToRun(40);
        Assert.Equal("Running", model.State);
        Assert.Equal("%40", model.PercentText);
        Assert.False(model.StartCommand.CanExecute(null));
        Assert.False(model.SettingsCommand.CanExecute(null));
        model.PretendToRun(null);
        Assert.Equal("Idle", model.State);
        Assert.True(model.StartCommand.CanExecute(null));
    });

    [Fact]
    public void AMissingFolderIsAnEmptyList() => Use(model =>
    {
        Assert.False(model.HasReports);
        Assert.False(model.HasThisDevice);
        Assert.Empty(model.Recent);
        Assert.Null(model.Selected);
    }, "empty");

    [Fact]
    public void OtherLanguageChangesAllTexts() => Use(model =>
    {
        string title = model.Modes[0].Title, group = model.Reports[0].DayGroup, option = model.Options[0].Title;
        model.ToggleLanguageCommand.Execute(null);
        Assert.NotEqual(title, model.Modes[0].Title);
        Assert.NotEqual(group, model.Reports[0].DayGroup);
        Assert.NotEqual(option, model.Options[0].Title);
        model.ToggleLanguageCommand.Execute(null);
        Assert.Equal(title, model.Modes[0].Title);
    });

    [Fact]
    public void ChangingThemeAndLanguageKeepsTheWindow() => host.With(AppTheme.Light, "tr-TR", 1100, 800, window =>
    {
        foreach (string page in (string[])["Home", "Device", "Reports"])
        {
            window.Model.Page = page;
            window.Model.ToggleThemeCommand.Execute(null);
            AppHost.Settle();
            Assert.Equal(AppTheme.Dark, ThemeManager.CurrentTheme);
            window.Model.ToggleLanguageCommand.Execute(null);
            AppHost.Settle();
            Assert.Equal(page, window.Model.Page);
            Assert.Empty(Screen.Problems((FrameworkElement)window.Content, ((FrameworkElement)window.Content).ActualWidth));
            window.Model.ToggleThemeCommand.Execute(null);
            window.Model.ToggleLanguageCommand.Execute(null);
        }
    });

    /// <summary>The Tab key must reach the button that makes a report.</summary>
    [Fact]
    public void TheKeyboardReachesTheMainAction() => host.With(AppTheme.Light, "en-US", 1100, 800, window =>
    {
        AppHost.Settle();
        var content = (FrameworkElement)window.Content;
        ICommand[] main = [window.Model.StartCommand, window.Model.GoCommand];
        Button[] buttons = Screen.Visible(content).OfType<Button>().Where(b => b.Command is not null && main.Contains(b.Command)).ToArray();
        Assert.NotEmpty(buttons);
        Assert.All(buttons, b => Assert.True(b.Focusable && b.IsTabStop, Screen.Name(b)));

        // Every control that takes the focus also shows it
        Assert.All(Screen.Visible(content).OfType<Control>().Where(c => c is { Focusable: true, IsTabStop: true } and (System.Windows.Controls.Primitives.ButtonBase or ListBoxItem)), c => Assert.NotNull(c.FocusVisualStyle));
    });

    /// <summary>A screen reader selects a tab without a click.</summary>
    [Fact]
    public void SelectingATabOpensItsPage() => host.With(AppTheme.Light, "tr-TR", 1100, 800, window =>
    {
        MainViewModel model = window.Model;
        List<RadioButton> tabs = Screen.Visible((FrameworkElement)window.Content).OfType<RadioButton>().Where(r => r.GroupName == "Nav").ToList();
        Assert.Equal(["Home", "Device", "Reports"], tabs.Select(t => t.CommandParameter));
        foreach (RadioButton tab in tabs.AsEnumerable().Reverse())
        {
            ((System.Windows.Automation.Provider.ISelectionItemProvider)new System.Windows.Automation.Peers.RadioButtonAutomationPeer(tab)).Select();
            AppHost.Settle();
            Assert.Equal(tab.CommandParameter, model.Page);
            Assert.Same(tab, Assert.Single(tabs, t => t.IsChecked == true));
        }
    });

    [Fact]
    public void EveryKindOfReportCanBeChosen() => host.With(AppTheme.Light, "tr-TR", 1100, 800, window =>
    {
        foreach (ModeChoice choice in window.Model.Modes)
        {
            choice.IsChosen = true;
            AppHost.Settle();
            Assert.Same(choice, window.Model.Mode);
            Assert.Single(window.Model.Modes, m => m.IsChosen);
        }
    });

    [Fact]
    public void DeletingAsksFirstAndRemovesTheFiles()
    {
        string folder = SampleReports.Create(Path.Combine(AppHost.Folder, "delete"), "tr-TR");
        string pdf = string.Empty;
        host.With(AppTheme.Light, "tr-TR", 1100, 800, window =>
        {
            window.Model.Page = "Reports";
            ReportItem item = window.Model.Reports[2];
            pdf = item.Entry.PdfPath;
            Answer("BtnCancel");
            window.Model.DeleteCommand.Execute(item);
            Wait(() => !System.Windows.Application.Current.Windows.OfType<AppDialog>().Any());
            Assert.Equal(7, window.Model.ReportCount);
            Assert.True(File.Exists(pdf));
            Answer("BtnPrimary");
            window.Model.DeleteCommand.Execute(item);
            Wait(() => window.Model.ReportCount == 6);
            Assert.Equal(6, window.Model.ReportCount);
        }, path: folder);
        Assert.False(File.Exists(pdf));
    }

    /// <summary>The folder can hold reports of many computers; "this computer" must never show another one.</summary>
    [Fact]
    public void ThisComputerNeverShowsAnotherOne()
    {
        string folder = SampleReports.Create(Path.Combine(AppHost.Folder, "others"), "tr-TR", "CORP-DT-12", "CORP-LT-11");
        host.With(AppTheme.Light, "tr-TR", 1100, 800, window =>
        {
            Assert.True(window.Model.HasReports);
            Assert.Null(window.Model.ThisDevice);
        }, path: folder);
    }

    /// <summary>A report with hidden identity carries an alias, which only this computer can recognize as its own.</summary>
    [Fact]
    public void ThisComputerIsFoundBehindItsAlias()
    {
        string alias = SensitiveDataMasker.BuildHostAlias("CORP-LT-07", MaskAliasKeyStore.GetOrCreate());
        string folder = SampleReports.Create(Path.Combine(AppHost.Folder, "alias"), "tr-TR", "CORP-DT-12", alias);
        host.With(AppTheme.Light, "tr-TR", 1100, 800, window => Assert.Equal(alias, window.Model.ThisDevice?.Name), path: folder);
    }

    [Fact]
    public void ReadingShowsWhatIsDone() => Use(model =>
    {
        model.PretendToRun(62);
        Assert.Equal([true, true, true, false], model.RunSteps.Select(s => s.IsDone));
        model.PretendToRun(null);
        Assert.Empty(model.RunSteps);
    });

    [Fact]
    public void PreviewZoomStaysReadable() => Use(model =>
    {
        for (int i = 0; i < 20; i++) if (model.ZoomInCommand.CanExecute(null)) model.ZoomInCommand.Execute(null);
        Assert.Equal(2, model.PreviewZoom);
        for (int i = 0; i < 20; i++) if (model.ZoomOutCommand.CanExecute(null)) model.ZoomOutCommand.Execute(null);
        Assert.Equal(0.5, model.PreviewZoom);
        model.ZoomResetCommand.Execute(null);
        Assert.Equal("%100", model.PreviewZoomText);
        model.PreviewsWebPage = true;
        Assert.False(model.PreviewsPdf);
    });

    /// <summary>Hundreds of reports in one folder are normal in a company.</summary>
    [Fact]
    public void AListOfAThousandReportsOnlyDrawsWhatIsVisible()
    {
        string folder = SampleReports.Create(Path.Combine(AppHost.Folder, "many"), "tr-TR");
        string index = Path.Combine(folder, "Reports_Index.json");
        var archive = new ReportArchiveService();
        ReportArchiveEntry pattern = archive.LoadIndex(folder).Reports[0];
        var all = new ReportArchiveIndex();
        for (int i = 0; i < 1000; i++)
        {
            all.Reports.Add(new ReportArchiveEntry { Id = i.ToString("x8", System.Globalization.CultureInfo.InvariantCulture), DisplayName = $"Report {i}", ComputerName = "CORP-LT-07", CreatedAt = pattern.CreatedAt.AddDays(-i), PdfPath = pattern.PdfPath, HtmlPath = pattern.HtmlPath, JsonPath = pattern.JsonPath, Mode = pattern.Mode });
        }

        File.WriteAllText(index, System.Text.Json.JsonSerializer.Serialize(all));
        host.With(AppTheme.Light, "tr-TR", 1100, 800, window =>
        {
            window.Model.Page = "Reports";
            AppHost.Settle();
            Assert.Equal(1000, window.Model.ReportCount);
            int drawn = Screen.Visible((FrameworkElement)window.Content).OfType<ListBoxItem>().Count();
            Assert.InRange(drawn, 5, 60);
        }, path: folder);
    }

    [Fact]
    public void AContrastThemeOfWindowsWinsWhileTheProgramRuns() => host.With(AppTheme.Dark, "tr-TR", 1100, 800, window =>
    {
        var content = (FrameworkElement)window.Content;
        try
        {
            ThemeManager.HighContrastOverride = true;
            ThemeManager.Apply(AppTheme.Dark);
            foreach (string page in (string[])["Home", "Device", "Reports"])
            {
                window.Model.Page = page;
                AppHost.Settle();
                Assert.Empty(Screen.Problems(content, content.ActualWidth));
            }

            Assert.Equal(SystemColors.WindowColor, ((System.Windows.Media.SolidColorBrush)content.FindResource("CoverBrush")).Color);
        }
        finally
        {
            ThemeManager.HighContrastOverride = null;
            ThemeManager.Apply(AppTheme.Dark);
        }

        Assert.NotEqual(SystemColors.WindowColor, ((System.Windows.Media.SolidColorBrush)content.FindResource("CoverBrush")).Color);
    });

    /// <summary>Reports on a server that is out of reach seem to be missing, so the window says where they are.</summary>
    [Fact]
    public void AFolderOutOfReachIsNamedUntilThePersonClosesIt() => Use(model =>
    {
        model.TellFolderIsAway(@"\\files.example.test\Reports");
        Assert.Contains(@"\\files.example.test\Reports", model.Toast, StringComparison.Ordinal);
        Assert.Contains(model.OutputDirectory, model.Toast, StringComparison.Ordinal);
        Assert.True(model.ToastIsError);
        model.DismissToastCommand.Execute(null);
        Assert.Empty(model.Toast);
    });

    /// <summary>The buttons of the finished report keep working after its files got another name.</summary>
    [Fact]
    public void ARenamedReportStillOpensFromItsResult()
    {
        string folder = SampleReports.Create(Path.Combine(AppHost.Folder, "rename"), "tr-TR");
        host.With(AppTheme.Light, "tr-TR", 1100, 800, window =>
        {
            MainViewModel model = window.Model;
            model.ShowResult(SampleReports.Result(model, "tr-TR"));
            string before = model.LastReport!.Files.PdfPath;
            Press<RenameReportDialog>("BtnConfirm", dialog => ((TextBox)dialog.FindName("TxtNewName")).Text = "Demo Renamed");
            model.RenameCommand.Execute(model.Reports[0]);
            Wait(() => model.Reports[0].Name == "Demo Renamed" && !File.Exists(before));

            Assert.False(File.Exists(before));
            Assert.True(File.Exists(model.LastReport.Files.PdfPath), model.LastReport.Files.PdfPath);
            Assert.True(File.Exists(model.LastReport.Files.HtmlPath));
            Assert.True(File.Exists(model.LastReport.Files.JsonPath));
            Assert.All(model.ResultFiles, f => Assert.True(File.Exists(f.Path), f.Path));
            Assert.Equal("Demo Renamed", model.LastReport.Files.BaseFileName);
        }, path: folder);
    }

    /// <summary>Reports cannot be deleted or exported while a new one is written.</summary>
    [Fact]
    public void SeveralReportsWaitForTheRun() => Use(model =>
    {
        model.Reports[0].IsChecked = true;
        model.Reports[1].IsChecked = true;
        ICommand[] commands = [model.DeleteCheckedCommand, model.CompareCheckedCommand, model.InventoryCommand, model.CheckAllCommand];
        Assert.All(commands, c => Assert.True(c.CanExecute(null)));
        model.PretendToRun(40);
        Assert.All(commands, c => Assert.False(c.CanExecute(null)));
        model.PretendToRun(null);
        Assert.All(commands, c => Assert.True(c.CanExecute(null)));
    });

    /// <summary>The network is gone while the window is open: an empty list would look as if the reports were lost.</summary>
    [Fact]
    public void TheListStaysWhenItsServerIsGone() => Use(model =>
    {
        typeof(MainViewModel).GetProperty(nameof(MainViewModel.OutputDirectory))!.SetValue(model, @"\\192.0.2.10\Reports");
        model.RefreshCommand.Execute(null);
        Assert.Equal(7, model.Reports.Count);
        Assert.True(model.ToastIsError);
        Assert.Contains(@"\\192.0.2.10\Reports", model.Toast, StringComparison.Ordinal);
    });

    /// <summary>"Reset" also counts when the usual folder is in use already: a saved folder that is out of reach is forgotten then.</summary>
    [Fact]
    public void SettingsKnowWhetherAFolderWasChosen() => host.WithOther(AppTheme.Light, "tr-TR", "settings", window =>
    {
        var settings = (SettingsWindow)window;
        Assert.False(settings.FolderWasChosen);
        ((Button)settings.FindName("BtnResetDefault")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.True(settings.FolderWasChosen);
    });

    /// <summary>The masked copy takes a moment. Closing the window meanwhile ends the action quietly.</summary>
    [Fact]
    public void ClosingTheShareWindowEndsWhatItWasDoing()
    {
        string folder = SampleReports.Create(Path.Combine(AppHost.Folder, "share-close"), "tr-TR", "CORP-LT-07");
        host.Styled(AppTheme.Light, () =>
        {
            Exception? problem = null;
            void Note(object sender, DispatcherUnhandledExceptionEventArgs e)
            {
                problem = e.Exception;
                e.Handled = true;
            }

            Dispatcher.CurrentDispatcher.UnhandledException += Note;
            try
            {
                var window = new ShareReportWindow(new JsonLocalizer("tr-TR"), new ReportArchiveService().LoadIndex(folder).Reports[0], folder)
                {
                    Left = -20000, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false,
                };
                window.Show();
                ((System.Windows.Controls.Primitives.ToggleButton)window.FindName("TglHideIdentity")).IsChecked = true;
                var save = (Button)window.FindName("BtnSave");
                save.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Assert.False(save.IsEnabled);
                window.Close();
                Wait(() => save.IsEnabled);
                AppHost.Settle();
                Assert.True(save.IsEnabled);
                Assert.Null(problem);
            }
            finally
            {
                Dispatcher.CurrentDispatcher.UnhandledException -= Note;
            }
        });
    }

    private void Use(Action<MainViewModel> action, string? archive = null) => host.With(AppTheme.Light, "tr-TR", 1100, 800, window => action(window.Model), archive);

    /// <summary>Presses a button of the next message window, which waits for its answer.</summary>
    private static void Answer(string button) => Press<AppDialog>(button);

    private static void Press<T>(string button, Action<T>? first = null)
        where T : Window
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(20) };
        timer.Tick += (_, _) =>
        {
            if (System.Windows.Application.Current.Windows.OfType<T>().FirstOrDefault(d => d.IsLoaded) is not { } dialog) return;
            timer.Stop();
            first?.Invoke(dialog);
            ((Button)dialog.FindName(button)).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        };
        timer.Start();
    }

    private static void Wait(Func<bool> done)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(5);
        while (!done() && DateTime.UtcNow < end)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            Thread.Sleep(10);
        }
    }
}
