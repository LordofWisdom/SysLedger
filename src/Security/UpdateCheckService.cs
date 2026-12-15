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
                DateTimeOffset.TryParse(pubEl.GetString(), out DateTimeOffset dto))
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
                LatestVersion = latestVer!.ToString(3),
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

        return cand! > cur!;
    }

    public static bool TryParseSemVer(string? raw, out Version? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        string s = raw.Trim();
        if (s.StartsWith('v') || s.StartsWith('V')) s = s[1..];
        int dash = s.IndexOf('-');
        if (dash >= 0) s = s[..dash];
        int plus = s.IndexOf('+');
        if (plus >= 0) s = s[..plus];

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
