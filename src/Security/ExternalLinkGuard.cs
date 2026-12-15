using System.Diagnostics;

namespace ITDeviceReporting.Security;

/// <summary>
/// Strictly whitelists external HTTPS profile links so UI navigation can never execute arbitrary URIs or local files.
/// </summary>
public static class ExternalLinkGuard
{
    public const string AuthorName = "Mustafa Gültekin";
    public const string GitHubProfileUrl = "https://github.com/LordofWisdom";
    public const string LinkedInProfileUrl = "https://www.linkedin.com/in/mustafa1gultekin/";

    private static readonly HashSet<string> AllowedUrls = new(StringComparer.OrdinalIgnoreCase)
    {
        GitHubProfileUrl,
        LinkedInProfileUrl
    };

    public static bool IsAllowedExternalUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        string trimmed = url.Trim();
        if (!AllowedUrls.Contains(trimmed)) return false;

        return Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri)
            && uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(uri.Host);
    }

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
}
