using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace ITDeviceReporting.Security;

public sealed class UpdateCheckResult
{
    public bool Succeeded { get; init; }
    public bool IsUpdateAvailable { get; init; }
    public string CurrentVersion { get; init; } = string.Empty;
    public string LatestVersion { get; init; } = string.Empty;
    public DateTimeOffset? PublishedAt { get; init; }
    public string ReleaseNotes { get; init; } = string.Empty;
    public string ReleasePageUrl { get; init; } = ExternalLinkGuard.GitHubReleasesUrl;
    public string ErrorCategory { get; init; } = string.Empty;
}

/// <summary>
/// Privacy-preserving, single-shot startup version checker querying only the pinned official
/// GitHub Releases API over HTTPS with strict TLS validation, zero telemetry headers,
/// a 5-second timeout, and no automatic execution of unsigned binaries.
/// </summary>
public sealed class UpdateCheckService
{
    public const string PinnedLatestReleaseApiUrl = "https://api.github.com/repos/LordofWisdom/SysLedger/releases/latest";
    private const int MaxResponseBytes = 256 * 1024;

    private int _checkedThisSession;

    /// <summary>
    /// Performs at most ONE HTTPS check per application session. Fails silently and cleanly when offline.
    /// </summary>
    public async Task<UpdateCheckResult> CheckOnceAsync(string currentVersion, CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref _checkedThisSession, 1) == 1)
        {
            return new UpdateCheckResult
            {
                Succeeded = false,
                CurrentVersion = currentVersion,
                ErrorCategory = "AlreadyCheckedThisSession"
            };
        }

        try
        {
            using var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                ConnectTimeout = TimeSpan.FromSeconds(4)
            };

            using var client = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(5),
                MaxResponseContentBufferSize = MaxResponseBytes
            };

            using var request = new HttpRequestMessage(HttpMethod.Get, PinnedLatestReleaseApiUrl);
            // Minimal, non-identifying headers: zero OS, hardware, hostname, or user metadata
            request.Headers.UserAgent.Clear();
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("SysLedger-UpdateCheck", "1.0"));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

            using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new UpdateCheckResult
                {
                    Succeeded = false,
                    CurrentVersion = currentVersion,
                    ErrorCategory = $"Http{(int)response.StatusCode}"
                };
            }

            string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return ParseGitHubReleaseJson(json, currentVersion);
        }
        catch (OperationCanceledException)
        {
            return new UpdateCheckResult
            {
                Succeeded = false,
                CurrentVersion = currentVersion,
                ErrorCategory = "TimeoutOrCanceled"
            };
        }
        catch (HttpRequestException)
        {
            return new UpdateCheckResult
            {
                Succeeded = false,
                CurrentVersion = currentVersion,
                ErrorCategory = "OfflineOrNetworkError"
            };
        }
        catch
        {
            return new UpdateCheckResult
            {
                Succeeded = false,
                CurrentVersion = currentVersion,
                ErrorCategory = "UnexpectedError"
            };
        }
    }

    public static UpdateCheckResult ParseGitHubReleaseJson(string json, string currentVersion)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaxResponseBytes)
        {
            return new UpdateCheckResult
            {
                Succeeded = false,
                CurrentVersion = currentVersion,
                ErrorCategory = "InvalidPayload"
            };
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            if (root.TryGetProperty("draft", out JsonElement draftEl) && draftEl.ValueKind == JsonValueKind.True)
            {
                return new UpdateCheckResult { Succeeded = true, IsUpdateAvailable = false, CurrentVersion = currentVersion };
            }

            string tagName = root.TryGetProperty("tag_name", out JsonElement tagEl) && tagEl.ValueKind == JsonValueKind.String
                ? (tagEl.GetString() ?? string.Empty).Trim()
                : string.Empty;

            if (!TryParseSemVer(tagName, out Version? latestVer))
            {
                return new UpdateCheckResult
                {
                    Succeeded = false,
                    CurrentVersion = currentVersion,
                    ErrorCategory = "InvalidTagVersion"
                };
            }

            DateTimeOffset? publishedAt = null;
            if (root.TryGetProperty("published_at", out JsonElement pubEl) &&
                pubEl.ValueKind == JsonValueKind.String &&
                DateTimeOffset.TryParse(pubEl.GetString(), CultureInfo.InvariantCulture, out DateTimeOffset dto))
            {
                publishedAt = dto;
            }

            string rawBody = root.TryGetProperty("body", out JsonElement bodyEl) && bodyEl.ValueKind == JsonValueKind.String
                ? (bodyEl.GetString() ?? string.Empty).Trim()
                : string.Empty;
            if (rawBody.Length > 4000)
            {
                rawBody = rawBody[..4000] + "\n...";
            }

            // Never trust arbitrary html_url from API response; construct and strictly validate against pinned repo
            string candidateUrl = $"{ExternalLinkGuard.GitHubReleasesUrl}/tag/{tagName}";
            string safeReleaseUrl = ExternalLinkGuard.IsAllowedExternalUrl(candidateUrl)
                ? candidateUrl
                : ExternalLinkGuard.GitHubReleasesUrl;

            bool isNewer = IsNewerVersion(currentVersion, tagName);
            return new UpdateCheckResult
            {
                Succeeded = true,
                IsUpdateAvailable = isNewer,
                CurrentVersion = NormalizeVersionDisplay(currentVersion),
                LatestVersion = PreReleaseOf(tagName) is { Length: > 0 } preRelease ? $"{latestVer!.ToString(3)}-{preRelease}" : latestVer!.ToString(3),
                PublishedAt = publishedAt,
                ReleaseNotes = rawBody,
                ReleasePageUrl = safeReleaseUrl
            };
        }
        catch
        {
            return new UpdateCheckResult
            {
                Succeeded = false,
                CurrentVersion = currentVersion,
                ErrorCategory = "JsonParseError"
            };
        }
    }

    public static bool IsNewerVersion(string currentVersion, string candidateVersion)
    {
        if (!TryParseSemVer(currentVersion, out Version? cur) || !TryParseSemVer(candidateVersion, out Version? cand))
        {
            return false;
        }

        int core = cand!.CompareTo(cur);
        return core != 0 ? core > 0 : ComparePreRelease(PreReleaseOf(candidateVersion), PreReleaseOf(currentVersion)) > 0;
    }

    /// <summary>The part after the hyphen, without build metadata: "beta.2" in "v0.9.7-beta.2+abc". Empty for a release.</summary>
    private static string PreReleaseOf(string raw)
    {
        string s = raw.Trim();
        int plus = s.IndexOf('+');
        if (plus >= 0) s = s[..plus];
        int dash = s.IndexOf('-');
        return dash >= 0 ? s[(dash + 1)..] : string.Empty;
    }

    /// <summary>Order of Semantic Versioning 2.0, section 11: a release is newer than its pre-releases, numbers are compared as numbers.</summary>
    private static int ComparePreRelease(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0) return (a.Length == 0).CompareTo(b.Length == 0);

        string[] left = a.Split('.');
        string[] right = b.Split('.');
        for (int i = 0; i < Math.Min(left.Length, right.Length); i++)
        {
            bool leftIsNumber = ulong.TryParse(left[i], NumberStyles.None, CultureInfo.InvariantCulture, out ulong l);
            bool rightIsNumber = ulong.TryParse(right[i], NumberStyles.None, CultureInfo.InvariantCulture, out ulong r);
            int order = leftIsNumber && rightIsNumber ? l.CompareTo(r)
                : leftIsNumber != rightIsNumber ? (leftIsNumber ? -1 : 1)
                : string.CompareOrdinal(left[i], right[i]);
            if (order != 0) return order;
        }

        return left.Length.CompareTo(right.Length);
    }

    public static bool TryParseSemVer(string? raw, out Version? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        string s = raw.Trim();
        if (s.StartsWith('v') || s.StartsWith('V')) s = s[1..];
        int end = s.IndexOfAny(['-', '+']);
        if (end >= 0) s = s[..end];

        if (!Version.TryParse(s, out Version? parsed)) return false;
        version = new Version(
            Math.Max(0, parsed.Major),
            Math.Max(0, parsed.Minor),
            Math.Max(0, parsed.Build));
        return true;
    }

    public static string NormalizeVersionDisplay(string raw) =>
        TryParseSemVer(raw, out Version? v) ? v!.ToString(3) : raw.TrimStart('v', 'V');

    public static string ComputeSha256Hex(string filePath)
    {
        using FileStream fs = File.OpenRead(filePath);
        byte[] hash = SHA256.HashData(fs);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
