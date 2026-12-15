using System.Windows;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.App;

public partial class LanguageWindow : Window
{
    private readonly ILocalizer _localizer;
    public string? SelectedLanguageCode { get; private set; }

    public LanguageWindow(ILocalizer localizer)
    {
        _localizer = localizer;
        InitializeComponent();
        ThemeManager.AttachTitleBarTheme(this);
    }

    private void OnSelectTurkish(object sender, RoutedEventArgs e)
    {
        SelectedLanguageCode = JsonLocalizer.TurkishCode;
        _localizer.SetLanguage(SelectedLanguageCode);
        DialogResult = true;
        Close();
    }

    private void OnSelectEnglish(object sender, RoutedEventArgs e)
    {
        SelectedLanguageCode = JsonLocalizer.EnglishCode;
        _localizer.SetLanguage(SelectedLanguageCode);
        DialogResult = true;
        Close();
    }
}
