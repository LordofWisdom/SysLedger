using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ITDeviceReporting.App.Controls;
using ITDeviceReporting.App.ViewModels;
using ITDeviceReporting.App.Views;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.DataCollection;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.App;

/// <summary>The main window: size, keyboard and life time. What it shows is <see cref="Shell"/>, what it does is <see cref="MainViewModel"/>.</summary>
#pragma warning disable CA1001 // Closed disposes the token source; WPF never calls Dispose on a window
public sealed class MainWindow : Window
#pragma warning restore CA1001
{
    private readonly CancellationTokenSource _closing = new();

    public MainWindow(ILocalizer localizer, string outputDirectory, UserPreferences preferences, ReportMode? autoRun = null, Func<LiveDevice>? readLive = null)
    {
        Model = new MainViewModel(localizer, preferences, outputDirectory, ElevationHelper.IsAdministrator(), readLive) { Owner = this };
        DataContext = Model;
        Icon = new BitmapImage(new Uri("pack://application:,,,/SysLedger;component/Resources/app.ico"));
        Width = 1280;
        Height = 820;
        MinWidth = 640;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Rect area = SystemParameters.WorkArea;
        if (area.Height > 0 && Height > area.Height - 24) Height = Math.Max(MinHeight, area.Height - 24);
        if (area.Width > 0 && Width > area.Width - 24) Width = Math.Max(MinWidth, area.Width - 24);

        SetResourceReference(BackgroundProperty, "CoverBrush");
        SetResourceReference(ForegroundProperty, "TextPrimaryBrush");
        FontSize = 14;
        SetBinding(TitleProperty, nameof(MainViewModel.AppTitle));
        ThemeManager.AttachTitleBarTheme(this);
        Content = new Shell();

        SizeChanged += (_, e) => UseWidth(e.NewSize.Width);
        UseWidth(Width);
        ThemeManager.ThemeChanged += OnThemeChanged;
        Model.CloseRequested += Close;
        Model.SearchRequested += FocusSearch;
        PreviewKeyDown += OnKey;
        Activated += (_, _) => Model.KeepLive(true);
        Deactivated += (_, _) => Model.KeepLive(false);
        Loaded += async (_, _) =>
        {
            _ = Model.CheckForUpdatesAsync(_closing.Token);
            if (autoRun is { } mode) await Model.RunAsync(mode, asAdministrator: false);
        };
        Closing += (_, _) =>
        {
            _closing.Cancel();
            Model.CancelBecauseClosing();
        };
        Closed += (_, _) =>
        {
            ThemeManager.ThemeChanged -= OnThemeChanged;
            foreach (ReportPreview preview in Find<ReportPreview>(this)) preview.Dispose();
            Model.Dispose();
            _closing.Dispose();
        };
    }

    public MainViewModel Model { get; }

    private void UseWidth(double width) => Model.Width = width < 800 ? "Narrow" : width < 1120 ? "Medium" : "Wide";

    private void OnThemeChanged(AppTheme theme) => Model.OnThemeChanged();

    private void FocusSearch() => Dispatcher.BeginInvoke(() =>
    {
        TextBox? search = Find<TextBox>(this).FirstOrDefault(b => b.IsVisible && Equals(b.Tag, "Search"));
        search?.Focus();
    }, System.Windows.Threading.DispatcherPriority.Background);

    private void OnKey(object sender, KeyEventArgs e)
    {
        ICommand? command = null;
        object? parameter = null;
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            (command, parameter) = e.Key switch
            {
                Key.D1 or Key.NumPad1 => (Model.GoCommand, "Home"),
                Key.D2 or Key.NumPad2 => (Model.GoCommand, "Device"),
                Key.D3 or Key.NumPad3 => (Model.GoCommand, "Reports"),
                Key.F => (Model.FindCommand, null),
                Key.N => (Model.NewReportCommand, null),
                Key.T => (Model.ToggleThemeCommand, (object?)null),
                _ => (null, null),
            };
        }
        else if (Keyboard.Modifiers == ModifierKeys.None)
        {
            bool inList = Keyboard.FocusedElement is ListBoxItem { DataContext: ReportItem };
            command = e.Key switch
            {
                Key.F5 => Model.RefreshCommand,
                Key.Enter when inList => Model.OpenCommand,
                Key.F2 when inList => Model.RenameCommand,
                Key.Delete when inList => Model.DeleteCommand,
                _ => null,
            };
        }

        if (command is null) return;
        if (command.CanExecute(parameter)) command.Execute(parameter);
        e.Handled = true;
    }

    internal static IEnumerable<T> Find<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (T below in Find<T>(child)) yield return below;
        }
    }
}
