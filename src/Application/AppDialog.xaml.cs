using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.App;

public enum DialogKind
{
    Info,
    Success,
    Warning,
    Danger
}

public enum DialogAnswer
{
    Cancel,
    Primary,
    Secondary
}

/// <summary>
/// The one message window of the application. Its buttons say what they do ("Delete 3 Reports") instead of "Yes" and
/// "No", it follows the light and dark theme, and Escape or the close button always means "do nothing".
/// </summary>
public partial class AppDialog : Window
{
    private const string InfoIcon = "M11,9H13V7H11M12,20C7.59,20 4,16.41 4,12C4,7.59 7.59,4 12,4C16.41,4 20,7.59 20,12C20,16.41 16.41,20 12,20M12,2A10,10 0 0,0 2,12A10,10 0 0,0 12,22A10,10 0 0,0 22,12A10,10 0 0,0 12,2M11,17H13V11H11V17Z";
    private const string SuccessIcon = "M9,16.17L4.83,12L3.41,13.41L9,19L21,7L19.59,5.59L9,16.17Z";
    private const string WarningIcon = "M13,14H11V9H13M13,18H11V16H13M1,21H23L12,2L1,21Z";
    private const string DeleteIcon = "M19,4H15.5L14.5,3H9.5L8.5,4H5V6H19M6,19A2,2 0 0,0 8,21H16A2,2 0 0,0 18,19V7H6V19Z";

    private DialogAnswer _answer = DialogAnswer.Cancel;

    private AppDialog(string title, string message, DialogKind kind)
    {
        InitializeComponent();
        ThemeManager.AttachTitleBarTheme(this);
        Title = title;
        TxtHeading.Text = title;
        TxtMessage.Text = message;
        AutomationProperties.SetHelpText(this, message);

        (string icon, string background, string foreground) = kind switch
        {
            DialogKind.Success => (SuccessIcon, "BadgeGreenBgBrush", "BadgeGreenFgBrush"),
            DialogKind.Warning => (WarningIcon, "BadgeAmberBgBrush", "BadgeAmberFgBrush"),
            DialogKind.Danger => (DeleteIcon, "BadgeRedBgBrush", "BadgeRedFgBrush"),
            _ => (InfoIcon, "BadgeBlueBgBrush", "BadgeBlueFgBrush"),
        };
        IconPath.Data = Geometry.Parse(icon);
        IconPath.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, foreground);
        IconHost.SetResourceReference(Border.BackgroundProperty, background);
    }

    /// <summary>Tells the user something. There is nothing to decide.</summary>
    public static void Inform(DependencyObject? host, ILocalizer loc, string title, string message, DialogKind kind = DialogKind.Info)
    {
        var dialog = new AppDialog(title, message, kind);
        dialog.SetButtons(loc.Get("dialog.ok"), secondary: null, cancel: null);
        dialog.ShowFor(host);
    }

    /// <summary>Asks for one decision. A dangerous action never sits on the Enter key.</summary>
    public static bool Confirm(DependencyObject? host, ILocalizer loc, string title, string message, string action, DialogKind kind = DialogKind.Info)
    {
        var dialog = new AppDialog(title, message, kind);
        dialog.SetButtons(action, secondary: null, loc.Get("dialog.cancel"), dangerous: kind is DialogKind.Danger or DialogKind.Warning);
        return dialog.ShowFor(host) == DialogAnswer.Primary;
    }

    /// <summary>Offers two ways to go on, with an optional check box such as "do not ask again".</summary>
    public static DialogAnswer Choose(
        DependencyObject? host,
        ILocalizer loc,
        string title,
        string message,
        string primary,
        string secondary,
        string? option,
        out bool optionChecked)
    {
        var dialog = new AppDialog(title, message, DialogKind.Info);
        dialog.SetButtons(primary, secondary, loc.Get("dialog.cancel"));
        if (option is not null)
        {
            dialog.ChkOption.Content = option;
            dialog.ChkOption.Visibility = Visibility.Visible;
        }

        DialogAnswer answer = dialog.ShowFor(host);
        optionChecked = dialog.ChkOption.IsChecked == true;
        return answer;
    }

    private void SetButtons(string primary, string? secondary, string? cancel, bool dangerous = false)
    {
        BtnPrimary.Content = primary;
        BtnSecondary.Content = secondary;
        BtnSecondary.Visibility = secondary is null ? Visibility.Collapsed : Visibility.Visible;
        BtnCancel.Content = cancel;
        BtnCancel.Visibility = cancel is null ? Visibility.Collapsed : Visibility.Visible;

        if (dangerous) BtnPrimary.SetResourceReference(StyleProperty, "DangerSolidButton");
        Button safe = dangerous ? BtnCancel : BtnPrimary;
        safe.IsDefault = true;
        (cancel is null ? BtnPrimary : BtnCancel).IsCancel = true;
        Loaded += (_, _) => safe.Focus();
    }

    private DialogAnswer ShowFor(DependencyObject? host)
    {
        Window? owner = host as Window ?? (host is null ? null : GetWindow(host));
        if (owner is { IsLoaded: true, IsVisible: true })
        {
            Owner = owner;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = true;
        }

        ShowDialog();
        return _answer;
    }

    private void Finish(DialogAnswer answer)
    {
        _answer = answer;
        Close();
    }

    private void OnPrimary(object sender, RoutedEventArgs e) => Finish(DialogAnswer.Primary);
    private void OnSecondary(object sender, RoutedEventArgs e) => Finish(DialogAnswer.Secondary);
    private void OnCancel(object sender, RoutedEventArgs e) => Finish(DialogAnswer.Cancel);
}
