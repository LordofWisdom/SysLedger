using System.Globalization;
using System.Windows;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.App;

public partial class UpdateDialog : Window
{
    private readonly UpdateCheckResult _update;

    public UpdateDialog(ILocalizer loc, UpdateCheckResult update)
    {
        _update = update;
        InitializeComponent();
        ThemeManager.AttachTitleBarTheme(this);

        Title = loc.Get("update.dialogTitle");
        TxtTitle.Text = loc.Format("update.bannerText", update.LatestVersion);
        TxtVersionCompare.Text = loc.Format("update.versionCompare", update.CurrentVersion, update.LatestVersion);
        TxtPublishedDate.Text = update.PublishedAt.HasValue
            ? loc.Format("update.publishedAt", update.PublishedAt.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))
            : string.Empty;
        TxtNotesHeading.Text = loc.Get("update.notesHeading");
        TxtReleaseNotes.Text = string.IsNullOrWhiteSpace(update.ReleaseNotes)
            ? loc.Get("update.notesEmpty")
            : update.ReleaseNotes;
        TxtSecurityNotice.Text = loc.Get("update.securityNotice");
        BtnOpenRelease.Content = loc.Get("update.openDownloadPage");
        BtnLater.Content = loc.Get("update.later");
    }

    private void OnOpenRelease(object sender, RoutedEventArgs e)
    {
        ExternalLinkGuard.TryOpenWhitelistedUrl(_update.ReleasePageUrl);
        DialogResult = true;
        Close();
    }

    private void OnLater(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
