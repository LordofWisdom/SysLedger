using System.Windows;
using System.Windows.Controls;
using ITDeviceReporting.DataCollection;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;
using Microsoft.Win32;

namespace ITDeviceReporting.App;

public partial class SettingsWindow : Window
{
    private readonly ILocalizer _loc;
    public string SelectedOutputDirectory { get; private set; }
    public AppTheme SelectedTheme { get; private set; }
    public bool IncludeDocx { get; private set; }
    public bool IncludeInstalledSoftware { get; private set; }
    public bool MaskSensitiveData { get; private set; }

    public SettingsWindow(
        ILocalizer localizer,
        string currentOutputDirectory,
        AppTheme currentTheme,
        bool includeDocx,
        bool includeInstalledSoftware,
        bool maskSensitiveData = false)
    {
        _loc = localizer;
        SelectedOutputDirectory = currentOutputDirectory;
        SelectedTheme = currentTheme;
        IncludeDocx = includeDocx;
        IncludeInstalledSoftware = includeInstalledSoftware;
        MaskSensitiveData = maskSensitiveData;
        InitializeComponent();
        ThemeManager.AttachTitleBarTheme(this);

        Title = _loc.Get("settings.title");
        TxtOutputLabel.Text = _loc.Get("settings.outputFolder");
        TxtOutputHint.Text = _loc.Get("settings.outputHint");
        BtnBrowse.Content = _loc.Get("settings.browse");
        BtnResetDefault.Content = _loc.Get("settings.resetDefault");
        TxtLangLabel.Text = _loc.Get("settings.language");
        TxtThemeLabel.Text = _loc.Get("settings.theme");
        CmbThemeLight.Content = _loc.Get("theme.light");
        CmbThemeDark.Content = _loc.Get("theme.dark");
        TxtOptionsLabel.Text = _loc.Get("settings.options");
        ChkIncludeDocx.Content = _loc.Get("settings.includeDocx");
        ChkIncludeSoftware.Content = _loc.Get("settings.includeSoftware");
        ChkMaskSensitive.Content = _loc.Get("settings.maskSensitive");
        BtnSave.Content = _loc.Get("settings.save");
        BtnClose.Content = _loc.Get("settings.close");

        TxtFolder.Text = currentOutputDirectory;
        CmbLanguage.SelectedIndex = _loc.LanguageCode == JsonLocalizer.EnglishCode ? 1 : 0;
        CmbTheme.SelectedIndex = currentTheme == AppTheme.Dark ? 1 : 0;
        ChkIncludeDocx.IsChecked = includeDocx;
        ChkIncludeSoftware.IsChecked = includeInstalledSoftware;
        ChkMaskSensitive.IsChecked = maskSensitiveData;
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = _loc.Get("settings.outputFolder"),
            InitialDirectory = TxtFolder.Text
        };

        if (dialog.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
        {
            TxtFolder.Text = dialog.FolderName;
        }
    }

    private void OnResetDefault(object sender, RoutedEventArgs e)
    {
        TxtFolder.Text = ElevationHelper.ResolveDefaultReportsDirectory();
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        try
        {
            SelectedOutputDirectory = PathSecurity.ValidateOutputDirectory(TxtFolder.Text);
            if (CmbLanguage.SelectedItem is ComboBoxItem item && item.Tag is string langCode)
            {
                _loc.SetLanguage(langCode);
            }

            if (CmbTheme.SelectedItem is ComboBoxItem themeItem && themeItem.Tag is string themeTag)
            {
                SelectedTheme = ThemeManager.Parse(themeTag);
            }

            IncludeDocx = ChkIncludeDocx.IsChecked == true;
            IncludeInstalledSoftware = ChkIncludeSoftware.IsChecked == true;
            MaskSensitiveData = ChkMaskSensitive.IsChecked == true;

            DialogResult = true;
            Close();
        }
        catch
        {
            MessageBox.Show(_loc.Get("settings.invalidPath"), _loc.Get("settings.title"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnClose(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
