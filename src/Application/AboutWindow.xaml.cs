using System.Windows;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.App;

public partial class AboutWindow : Window
{
    public AboutWindow(ILocalizer loc)
    {
        InitializeComponent();
        ThemeManager.AttachTitleBarTheme(this);
        Title = loc.Get("about.title");
        TxtAppTitle.Text = loc.Get("app.fullTitle");
        TxtVersion.Text = loc.Format("app.versionLabel", ITDeviceReporting.Core.AppInfo.Version);
        TxtDevBadge.Text = loc.Get("devStatus.badge");
        TxtDevStatus.Text = loc.Get("devStatus.label");
        TxtCreatedBy.Text = loc.Get("about.createdBy");
        TxtDesc.Text = loc.Get("about.description");
        TxtLicense.Text = loc.Get("about.license");
        TxtPrivacy.Text = loc.Get("about.privacy");
        TxtLinksTitle.Text = loc.Get("about.linksTitle");
        TxtGitHubBtn.Text = loc.Get("about.openGitHub");
        TxtLinkedInBtn.Text = loc.Get("about.openLinkedIn");
        BtnClose.Content = loc.Get("about.close");
    }

    private void OnOpenGitHub(object sender, RoutedEventArgs e) =>
        ExternalLinkGuard.TryOpenWhitelistedUrl(ExternalLinkGuard.GitHubProfileUrl);

    private void OnOpenLinkedIn(object sender, RoutedEventArgs e) =>
        ExternalLinkGuard.TryOpenWhitelistedUrl(ExternalLinkGuard.LinkedInProfileUrl);

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
