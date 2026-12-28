using System.Diagnostics;
using System.Text.RegularExpressions;

namespace ITDeviceReporting.Security;

/// <summary>
/// Strictly whitelists external HTTPS profile and official GitHub Release links so UI navigation
/// can never execute arbitrary URIs, untrusted hosts, or local files.
/// </summary>
public static partial class ExternalLinkGuard
{
    public const string AuthorName = "Mustafa Gültekin";
    public const string GitHubProfileUrl = "https://github.com/LordofWisdom";
    public const string LinkedInProfileUrl = "https://www.linkedin.com/in/mustafa1gultekin/";
    public const string GitHubReleasesUrl = "https://github.com/LordofWisdom/SysLedger/releases";
    private const string GitHubReleaseTagPrefix = "https://github.com/LordofWisdom/SysLedger/releases/tag/";

    private static readonly HashSet<string> AllowedUrls = new(StringComparer.OrdinalIgnoreCase)
    {
        GitHubProfileUrl,
        LinkedInProfileUrl,
        GitHubReleasesUrl
    };

    public static bool IsAllowedExternalUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        string trimmed = url.Trim();

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri) ||
            !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(uri.Host))
        {
            return false;
        }

        if (AllowedUrls.Contains(trimmed))
        {
            return true;
        }

        // Allow only pinned official repository release tag pages (e.g. .../releases/tag/v0.9.3)
        if (trimmed.StartsWith(GitHubReleaseTagPrefix, StringComparison.OrdinalIgnoreCase))
        {
            string tagPart = trimmed[GitHubReleaseTagPrefix.Length..];
            return SafeTagRegex().IsMatch(tagPart);
        }

        return false;
    }

    /// <summary>A new mail without a receiver. Subject and text are escaped, so they cannot add a receiver or an attachment.</summary>
    public static string MailDraft(string subject, string body) =>
        $"mailto:?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(body)}";

    public static bool TryOpenWhitelistedUrl(string? url)
    {
        if (!IsAllowedExternalUrl(url))
        {
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url!.Trim(),
                UseShellExecute = true
            });
            return true;
        }
        catch
        {
            return false;
        }
    }

    [GeneratedRegex(@"^v?\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$")]
    private static partial Regex SafeTagRegex();
}
