using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
    public bool CheckUpdatesOnStartup { get; private set; }
    public bool EnableNetworkProbe { get; private set; }

    public SettingsWindow(
        ILocalizer localizer,
        string currentOutputDirectory,
        AppTheme currentTheme,
        bool includeDocx,
        bool includeInstalledSoftware,
        bool maskSensitiveData = false,
        bool checkUpdatesOnStartup = true,
        bool enableNetworkProbe = false)
    {
        _loc = localizer;
        SelectedOutputDirectory = currentOutputDirectory;
        SelectedTheme = currentTheme;
        IncludeDocx = includeDocx;
        IncludeInstalledSoftware = includeInstalledSoftware;
        MaskSensitiveData = maskSensitiveData;
        CheckUpdatesOnStartup = checkUpdatesOnStartup;
        EnableNetworkProbe = enableNetworkProbe;

        InitializeComponent();
        Rect workArea = SystemParameters.WorkArea;
        if (workArea.Height > 0 && Height > workArea.Height - 24) Height = Math.Max(MinHeight, workArea.Height - 24);
        ThemeManager.AttachTitleBarTheme(this);

        Title = _loc.Get("settings.title");
        TxtHeaderTitle.Text = _loc.Get("settings.title");
        TxtHeaderSubtitle.Text = _loc.Get("settings.subtitle");

        TxtOutputLabel.Text = _loc.Get("settings.outputFolder");
        TxtOutputHint.Text = _loc.Get("settings.outputHint");
        BtnBrowse.Content = _loc.Get("settings.browse");
        BtnOpenCurrentFolder.Content = _loc.Get("settings.openFolder");
        BtnResetDefault.Content = _loc.Get("settings.resetDefault");

        TxtAppearanceSection.Text = _loc.Get("settings.appearanceSection");
        TxtLangLabel.Text = _loc.Get("settings.language");
        TxtThemeLabel.Text = _loc.Get("settings.themeShort");
        TxtThemePrintNote.Text = _loc.Get("settings.themePrintNote");
        CmbThemeLight.Content = _loc.Get("theme.light");
        CmbThemeDark.Content = _loc.Get("theme.dark");

        TxtOptionsLabel.Text = _loc.Get("settings.options");
        TxtSwTitle.Text = _loc.Get("settings.softwareTitle");
        TxtSwDesc.Text = _loc.Get("settings.includeSoftware");
        TxtMaskTitle.Text = _loc.Get("settings.maskTitle");
        TxtMaskDesc.Text = _loc.Get("settings.maskSensitive");
        TxtDocxTitle.Text = _loc.Get("settings.docxTitle");
        TxtDocxDesc.Text = _loc.Get("settings.includeDocx");

        TxtUpdateSection.Text = _loc.Get("settings.updateSection");
        TxtUpdateTitle.Text = _loc.Get("settings.checkUpdatesTitle");
        TxtUpdateDesc.Text = _loc.Get("settings.checkUpdatesDesc");
        TxtNetProbeTitle.Text = _loc.Get("settings.netProbeTitle");
        TxtNetProbeDesc.Text = _loc.Get("settings.netProbeDesc");

        BtnSave.Content = _loc.Get("settings.save");
        BtnClose.Content = _loc.Get("settings.close");

        TxtFolder.Text = currentOutputDirectory;
        TxtFolder.ToolTip = currentOutputDirectory;
        CmbLanguage.SelectedIndex = _loc.LanguageCode == JsonLocalizer.EnglishCode ? 1 : 0;
        CmbTheme.SelectedIndex = currentTheme == AppTheme.Dark ? 1 : 0;
        ChkIncludeDocx.IsChecked = includeDocx;
        ChkIncludeSoftware.IsChecked = includeInstalledSoftware;
        ChkMaskSensitive.IsChecked = maskSensitiveData;
        ChkCheckUpdates.IsChecked = checkUpdatesOnStartup;
        ChkEnableNetworkProbe.IsChecked = enableNetworkProbe;

        RefreshFolderStatusBadge();
    }

    private void OnFolderTextChanged(object sender, TextChangedEventArgs e)
    {
        TxtFolder.ToolTip = TxtFolder.Text;
        PanelFolderFeedback.Visibility = Visibility.Collapsed;
        RefreshFolderStatusBadge();
    }

    private void RefreshFolderStatusBadge()
    {
        string raw = (TxtFolder.Text ?? string.Empty).Trim();
        bool hasUnsafePathChars = raw.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ||
                                  raw.IndexOfAny(['*', '?', '<', '>', '|', '"']) >= 0;
        bool hasTraversalSegment = raw.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries)
            .Any(seg => seg.Equals("..", StringComparison.Ordinal));

        if (string.IsNullOrWhiteSpace(raw) || hasUnsafePathChars || hasTraversalSegment)
        {
            SetFolderBadge("BadgeRedBgBrush", "BadgeRedFgBrush", _loc.Get("settings.folderStatus.invalid"));
            BtnOpenCurrentFolder.IsEnabled = false;
            return;
        }

        // Avoid blocking UI thread with synchronous SMB timeouts while typing incomplete UNC paths (\\server\share)
        if (raw.StartsWith(@"\\", StringComparison.Ordinal))
        {
            SetFolderBadge("BadgeAmberBgBrush", "BadgeAmberFgBrush", _loc.Get("settings.folderStatus.willCreate"));
            BtnOpenCurrentFolder.IsEnabled = false;
            return;
        }

        try
        {
            string full = Path.GetFullPath(raw);
            if (Directory.Exists(full))
            {
                SetFolderBadge("BadgeGreenBgBrush", "BadgeGreenFgBrush", _loc.Get("settings.folderStatus.ready"));
                BtnOpenCurrentFolder.IsEnabled = true;
            }
            else
            {
                string? root = Path.GetPathRoot(full);
                if (!string.IsNullOrWhiteSpace(root) && Directory.Exists(root))
                {
                    SetFolderBadge("BadgeAmberBgBrush", "BadgeAmberFgBrush", _loc.Get("settings.folderStatus.willCreate"));
                    BtnOpenCurrentFolder.IsEnabled = false;
                }
                else
                {
                    SetFolderBadge("BadgeRedBgBrush", "BadgeRedFgBrush", _loc.Get("settings.folderStatus.invalid"));
                    BtnOpenCurrentFolder.IsEnabled = false;
                }
            }
        }
        catch
        {
            SetFolderBadge("BadgeRedBgBrush", "BadgeRedFgBrush", _loc.Get("settings.folderStatus.invalid"));
            BtnOpenCurrentFolder.IsEnabled = false;
        }
    }

    private void SetFolderBadge(string bgKey, string fgKey, string text)
    {
        if (TryFindResource(bgKey) is Brush bg) BadgeFolderStatus.Background = bg;
        if (TryFindResource(fgKey) is Brush fg)
        {
            DotFolderStatus.Fill = fg;
            TxtFolderStatus.Foreground = fg;
        }
        TxtFolderStatus.Text = text;
    }

    private void ShowInlineFeedback(string message, bool isError)
    {
        string bgKey = isError ? "BadgeRedBgBrush" : "BadgeGreenBgBrush";
        string fgKey = isError ? "BadgeRedFgBrush" : "BadgeGreenFgBrush";
        if (TryFindResource(bgKey) is Brush bg) PanelFolderFeedback.Background = bg;
        if (TryFindResource(fgKey) is Brush fg) TxtFolderFeedback.Foreground = fg;
        TxtFolderFeedback.Text = message;
        PanelFolderFeedback.Visibility = Visibility.Visible;
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = _loc.Get("settings.outputFolder"),
            InitialDirectory = Directory.Exists(TxtFolder.Text) ? TxtFolder.Text : ElevationHelper.ResolveDefaultReportsDirectory()
        };

        if (dialog.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
        {
            TxtFolder.Text = dialog.FolderName;
            ShowInlineFeedback(_loc.Get("settings.folderUpdated"), isError: false);
        }
    }

    private void OnOpenCurrentFolder(object sender, RoutedEventArgs e)
    {
        string path = (TxtFolder.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            ShowInlineFeedback(_loc.Get("settings.invalidPath"), isError: true);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch
        {
            ShowInlineFeedback(_loc.Get("settings.invalidPath"), isError: true);
        }
    }

    private void OnResetDefault(object sender, RoutedEventArgs e)
    {
        TxtFolder.Text = ElevationHelper.ResolveDefaultReportsDirectory();
        ShowInlineFeedback(_loc.Get("settings.folderResetSuccess"), isError: false);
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
            CheckUpdatesOnStartup = ChkCheckUpdates.IsChecked == true;
            EnableNetworkProbe = ChkEnableNetworkProbe.IsChecked == true;

            DialogResult = true;
            Close();
        }
        catch
        {
            ShowInlineFeedback(_loc.Get("settings.invalidPath"), isError: true);
        }
    }

    private void OnClose(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
