using System.Windows;
using System.Windows.Input;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.App;

public partial class RenameReportDialog : Window
{
    public string NewDisplayName { get; private set; } = string.Empty;

    public RenameReportDialog(ILocalizer loc, string currentName)
    {
        InitializeComponent();
        ThemeManager.AttachTitleBarTheme(this);
        Title = loc.Get("center.renameTitle");
        TxtPrompt.Text = loc.Get("center.renamePrompt");
        TxtNewName.Text = currentName;
        BtnCancel.Content = loc.Get("uac.cancel");
        BtnConfirm.Content = loc.Get("settings.save");

        Loaded += (_, _) =>
        {
            TxtNewName.Focus();
            TxtNewName.SelectAll();
        };
    }

    private void OnConfirm(object sender, RoutedEventArgs e)
    {
        string trimmed = TxtNewName.Text.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return;
        }

        NewDisplayName = trimmed;
        DialogResult = true;
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void OnInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            OnConfirm(sender, e);
        }
        else if (e.Key == Key.Escape)
        {
            OnCancel(sender, e);
        }
    }
}
