using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ITDeviceReporting.Core.Models;

namespace ITDeviceReporting.Core.Services;

/// <summary>
/// Redacts personally identifiable and asset-identifying fields (serial numbers, UUID, MAC, IPv4/IPv6,
/// USB/PnP instance IDs, RAM serials, usernames, user profile paths) and organization identifiers (computer name,
/// domain / workgroup name, Microsoft Entra tenant name, account prefixes) when generating shareable masked reports
/// (--mask / Settings toggle), while preserving technical diagnostics.
/// The computer name is replaced with a keyed, deterministic alias (HOST-xxxxxx) so masked reports from the same
/// installation stay comparable, yet the alias cannot be reversed without the local key.
/// </summary>
public static partial class SensitiveDataMasker
{
    public const string MaskedToken = "***";
    public const string HostAliasPrefix = "HOST-";
    private const string DefaultWorkgroupName = "WORKGROUP";

    /// <summary>Minimum length for an identifier to be replaced inside free text (avoids over-masking short tokens).</summary>
    private const int MinFreeTextIdentifierLength = 3;

    /// <summary>Identifiers shorter than this would be easy to guess from their first and last characters.</summary>
    private const int MinPartlyShownLength = 8;

    /// <summary>Account names and prefixes that exist on every computer and identify nobody.</summary>
    private static readonly HashSet<string> BuiltInAccountNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "AzureAD", "MicrosoftAccount", "NT AUTHORITY", "NT SERVICE", "BUILTIN", DefaultWorkgroupName,
        "SYSTEM", "LOCAL SERVICE", "NETWORK SERVICE", "Administrator", "Admin", "Guest", "User", "Owner", "Default", "Public", "Host",
        "Yönetici", "Yonetici", "Kullanıcı", "Kullanici", "Misafir",
    };

    public static void Apply(FullDeviceReport report) => Apply(report, aliasKey: null);

    /// <param name="report">Report to redact in place.</param>
    /// <param name="aliasKey">Per-installation secret for the computer-name alias. When null, a random key is used
    /// for this call only, so aliases are still non-reversible but not stable across runs.</param>
    public static void Apply(FullDeviceReport report, byte[]? aliasKey)
    {
        report.IsMasked = true;

        CoreInventoryData c = report.Core;
        byte[] key = aliasKey is { Length: > 0 } ? aliasKey : RandomNumberGenerator.GetBytes(32);

        // Capture raw sensitive strings BEFORE redacting so free-text fields (StandardFields, Warnings, Health)
        // can also replace exact literal matches cleanly.
        string rawTargetUser = report.TargetUser ?? string.Empty;
        string rawActiveUser = c.ActiveUser ?? string.Empty;
        string rawSerial = c.SerialNumber ?? string.Empty;
        string rawUuid = c.SystemUuid ?? string.Empty;

        string maskedTargetUser = MaskUser(rawTargetUser);
        string maskedActiveUser = MaskUser(rawActiveUser);
        string maskedSerial = MaskIdentifierIfReal(rawSerial);
        string maskedUuid = MaskUuid(rawUuid);

        // Organization identifiers: computer name(s), domain / workgroup, Entra tenant, account prefixes.
        IReadOnlyList<KeyValuePair<string, string>> identityTokens = BuildIdentityTokens(report, key);
        // Text that comes from Windows or a driver: an everyday word such as the department "Network" stays there.
        IReadOnlyList<KeyValuePair<string, string>> deviceTokens = WithoutEverydayWords(identityTokens, report.Handover);
        IReadOnlySet<string> versions = KnownVersions(report);
        string rawAssetTag = report.Handover?.AssetTag ?? string.Empty;

        report.TargetUser = maskedTargetUser;
        c.ActiveUser = maskedActiveUser;
        c.SerialNumber = maskedSerial;
        c.SystemUuid = maskedUuid;

        report.ComputerName = ReplaceIdentityTokens(report.ComputerName, identityTokens);
        c.ComputerName = ReplaceIdentityTokens(c.ComputerName, identityTokens);
        if (!string.IsNullOrWhiteSpace(c.Security.WorkplaceTenantName))
        {
            c.Security.WorkplaceTenantName = MaskedToken;
        }

        c.Security.JoinStatusText = ReplaceIdentityTokens(c.Security.JoinStatusText, deviceTokens);

        string Free(string? value) => ReplaceIdentityTokens(
            MaskFreeText(value, rawActiveUser, maskedActiveUser, rawSerial, maskedSerial, versions), identityTokens);

        string DeviceText(string? value) => ReplaceIdentityTokens(
            MaskFreeText(value, rawActiveUser, maskedActiveUser, rawSerial, maskedSerial, versions), deviceTokens);

        if (c.SerialVerification is not null)
        {
            c.SerialVerification.ResolvedSerial = MaskIdentifierIfReal(c.SerialVerification.ResolvedSerial);
            c.SerialVerification.ConflictSummary = Free(c.SerialVerification.ConflictSummary);
            foreach (SerialSourceReading src in c.SerialVerification.Sources)
            {
                src.Error = DeviceText(src.Error);
                if (!src.IsPlaceholder)
                {
                    src.RawValue = MaskIdentifierIfReal(src.RawValue);
                    src.CleanedValue = MaskIdentifierIfReal(src.CleanedValue);
                }
            }
        }

        foreach (PhysicalDiskInfo disk in c.PhysicalDisks)
        {
            disk.SerialNumber = MaskIdentifierIfReal(disk.SerialNumber);
        }

        foreach (RamModuleInfo ram in c.RamModules)
        {
            ram.SerialNumber = MaskIdentifierIfReal(ram.SerialNumber);
        }

        foreach (GpuInfo gpu in c.Gpus)
        {
            gpu.PnpDeviceId = MaskDeviceId(gpu.PnpDeviceId);
        }

        foreach (NetworkAdapterInfo net in c.NetworkAdapters)
        {
            net.Name = Free(net.Name);
            net.Description = DeviceText(net.Description);
            net.MacAddress = MaskMac(net.MacAddress);
            net.IpAddresses = MaskIpList(net.IpAddresses);
            net.Ipv4Addresses = MaskIpList(net.Ipv4Addresses);
            net.Ipv6Addresses = MaskIpList(net.Ipv6Addresses);
            net.DefaultGateway = MaskIpList(net.DefaultGateway);
            net.DnsServers = MaskIpList(net.DnsServers);
        }

        // A drive label is typed by the user and often holds a person's or company's name.
        foreach (LogicalDiskInfo volume in c.LogicalDisks)
        {
            if (!string.IsNullOrWhiteSpace(volume.VolumeName)) volume.VolumeName = MaskedToken;
        }

        foreach (InstalledSoftwareInfo sw in c.InstalledSoftware)
        {
            sw.InstallLocation = DeviceText(sw.InstallLocation);
            // In-house programs carry the name of the company. Only known names are replaced; versions stay as they are.
            sw.Name = ReplaceIdentityTokens(sw.Name, deviceTokens);
            sw.Publisher = ReplaceIdentityTokens(sw.Publisher, deviceTokens);
        }

        c.NetworkSummary = DeviceText(c.NetworkSummary);

        for (int i = 0; i < c.StandardFields.Count; i++)
        {
            KeyValuePair<string, string> kv = c.StandardFields[i];
            string val = kv.Value;
            if (!string.IsNullOrWhiteSpace(val))
            {
                if (!string.IsNullOrWhiteSpace(rawActiveUser) &&
                    string.Equals(val.Trim(), rawActiveUser.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    val = maskedActiveUser;
                }
                else if (!string.IsNullOrWhiteSpace(rawTargetUser) &&
                         string.Equals(val.Trim(), rawTargetUser.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    val = maskedTargetUser;
                }
                else if (!string.IsNullOrWhiteSpace(rawSerial) &&
                         string.Equals(val.Trim(), rawSerial.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    val = maskedSerial;
                }
                else if (!string.IsNullOrWhiteSpace(rawUuid) &&
                         string.Equals(val.Trim(), rawUuid.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    val = maskedUuid;
                }
                else
                {
                    val = DeviceText(val);
                }
            }

            c.StandardFields[i] = new KeyValuePair<string, string>(kv.Key, val);
        }

        if (report.Peripherals is not null)
        {
            foreach (PeripheralDevice p in report.Peripherals.PowerAndDocks
                .Concat(report.Peripherals.Keyboards)
                .Concat(report.Peripherals.Mice)
                .Concat(report.Peripherals.OtherPeripherals)
                .Concat(report.Peripherals.DisconnectedRegistered))
            {
                // Bluetooth names are chosen by people ("<name>'s phone"), so only the type of device is kept.
                bool namedByUser = p.DeviceId?.StartsWith("BTH", StringComparison.OrdinalIgnoreCase) == true;
                p.Model = namedByUser ? MaskedToken : DeviceText(p.Model);
                p.Details = DeviceText(p.Details);
                p.ConnectionType = DeviceText(p.ConnectionType);
                p.SerialNumber = MaskIdentifierIfReal(p.SerialNumber);
                p.DeviceId = MaskDeviceId(p.DeviceId);
                p.ContainerId = MaskUuid(p.ContainerId);
            }

            foreach (MonitorDetail m in report.Peripherals.Monitors)
            {
                m.SerialNumber = MaskIdentifierIfReal(m.SerialNumber);
                m.DeviceId = MaskDeviceId(m.DeviceId);
            }
        }

        if (report.Telemetry is not null)
        {
            report.Telemetry.TestedGateway = MaskIpList(report.Telemetry.TestedGateway);
            report.Telemetry.TestedDnsServer = MaskIpList(report.Telemetry.TestedDnsServer);
            foreach (SystemEventRecord ev in report.Telemetry.RecentImportantEvents)
            {
                ev.MessageSummary = Free(ev.MessageSummary);
                ev.Source = ReplaceIdentityTokens(ev.Source, deviceTokens);
            }

            List<string> crashedServices = report.Telemetry.ServiceCrashTopServices;
            for (int i = 0; i < crashedServices.Count; i++) crashedServices[i] = DeviceText(crashedServices[i]);
        }

        if (report.Handover is not null)
        {
            report.Handover.AssignedTo = MaskUser(report.Handover.AssignedTo);
            report.Handover.TechnicianName = MaskUser(report.Handover.TechnicianName);
            report.Handover.AssetTag = MaskIdentifier(rawAssetTag);
            // In a small company a job title alone can name the person.
            report.Handover.RecipientTitle = MaskUser(report.Handover.RecipientTitle);
            report.Handover.TechnicianTitle = MaskUser(report.Handover.TechnicianTitle);
            // Organization and department identify the company: masked like the domain and tenant (SL-040).
            report.Handover.OrganizationName = ReplaceIdentityTokens(report.Handover.OrganizationName, identityTokens);
            report.Handover.Department = ReplaceIdentityTokens(report.Handover.Department, identityTokens);
            report.Handover.DeliveryLocation = ReplaceIdentityTokens(report.Handover.DeliveryLocation, identityTokens);
            report.Handover.Notes = Free(report.Handover.Notes);
        }

        MaskPostEvaluation(report, rawActiveUser, maskedActiveUser, rawSerial, maskedSerial, deviceTokens, versions);
    }

    /// <summary>
    /// Redacts sensitive tokens from Health findings, impact factors, and collection warnings
    /// (called both inside Apply and again after HealthEvaluator.Evaluate as defense-in-depth).
    /// </summary>
    public static void MaskPostEvaluation(
        FullDeviceReport report,
        string? rawUser = null,
        string? maskedUser = null,
        string? rawSerial = null,
        string? maskedSerial = null,
        IReadOnlyList<KeyValuePair<string, string>>? identityTokens = null,
        IReadOnlySet<string>? knownVersions = null)
    {
        IReadOnlySet<string> versions = knownVersions ?? KnownVersions(report);
        string Free(string? value) =>
            ReplaceIdentityTokens(MaskFreeText(value, rawUser, maskedUser, rawSerial, maskedSerial, versions), identityTokens);

        if (report.Health is not null)
        {
            foreach (HealthFinding f in report.Health.Findings)
            {
                f.CurrentValue = Free(f.CurrentValue);
            }

            for (int i = 0; i < report.Health.ImpactFactors.Count; i++)
            {
                report.Health.ImpactFactors[i] = Free(report.Health.ImpactFactors[i]);
            }
        }

        foreach (CollectionWarning w in report.Warnings)
        {
            w.Reason = Free(w.Reason);
        }
    }

    /// <summary>
    /// Builds a deterministic, non-reversible alias for a computer name: HOST- + first 6 hex chars of
    /// HMAC-SHA256(key, upper-cased name). The same name and key always give the same alias.
    /// </summary>
    public static string BuildHostAlias(string? computerName, byte[] key)
    {
        if (string.IsNullOrWhiteSpace(computerName)) return computerName ?? string.Empty;
        ArgumentNullException.ThrowIfNull(key);

        byte[] mac = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(computerName.Trim().ToUpperInvariant()));
        return HostAliasPrefix + Convert.ToHexString(mac, 0, 3);
    }

    /// <summary>
    /// Extracts the domain or workgroup name from a join status text such as
    /// "Domain (corp.example.local)", "Hybrid Joined (corp.example.local + Entra ID)" or "Workgroup (WORKGROUP)".
    /// </summary>
    public static string ExtractJoinDomainName(string? joinStatusText)
    {
        if (string.IsNullOrWhiteSpace(joinStatusText)) return string.Empty;
        Match m = JoinDomainRegex().Match(joinStatusText);
        if (!m.Success) return string.Empty;

        string inner = m.Groups[1].Value;
        int plus = inner.IndexOf(" + ", StringComparison.Ordinal);
        return (plus >= 0 ? inner[..plus] : inner).Trim();
    }

    /// <summary>
    /// Creates a free-text redactor for text that is not part of the report (for example diagnostic log
    /// messages): standard pattern masking plus the report's organization identifiers and the local computer
    /// name, using the same keyed HOST-xxxxxx alias as <see cref="Apply(FullDeviceReport, byte[])"/>.
    /// Pass the unmasked report when available; an already masked report still covers the local computer name.
    /// </summary>
    public static Func<string?, string> CreateFreeTextRedactor(FullDeviceReport? rawReport, byte[] aliasKey)
    {
        ArgumentNullException.ThrowIfNull(aliasKey);
        var probe = new FullDeviceReport
        {
            ComputerName = rawReport?.ComputerName ?? string.Empty,
            TargetUser = rawReport?.TargetUser ?? string.Empty,
            Core = rawReport?.Core ?? new CoreInventoryData(),
            Handover = rawReport?.Handover,
        };
        IReadOnlyList<KeyValuePair<string, string>> tokens = BuildIdentityTokens(probe, aliasKey, Environment.MachineName);
        string activeUser = probe.Core.ActiveUser ?? string.Empty;
        string targetUser = probe.TargetUser ?? string.Empty;
        string maskedActive = MaskUser(activeUser);
        string maskedTarget = MaskUser(targetUser);
        string serial = probe.Core.SerialNumber ?? string.Empty;
        string maskedSerial = MaskIdentifierIfReal(serial);
        return value => ReplaceIdentityTokens(
            MaskFreeText(MaskFreeText(value, activeUser, maskedActive, serial, maskedSerial), targetUser, maskedTarget),
            tokens);
    }

    private static List<KeyValuePair<string, string>> BuildIdentityTokens(FullDeviceReport report, byte[] key, string? extraHostName = null)
    {
        var tokens = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        void Add(string? raw, string replacement)
        {
            if (string.IsNullOrWhiteSpace(raw)) return;
            string trimmed = raw.Trim();
            bool alreadyMasked = trimmed == MaskedToken ||
                (trimmed.StartsWith(HostAliasPrefix, StringComparison.Ordinal) && trimmed.Length == HostAliasPrefix.Length + 6);
            if (alreadyMasked) return;
            tokens.TryAdd(trimmed, replacement);
        }

        string reportHost = report.ComputerName ?? string.Empty;
        string coreHost = report.Core.ComputerName ?? string.Empty;
        Add(reportHost, BuildHostAlias(reportHost, key));
        Add(coreHost, BuildHostAlias(coreHost, key));
        Add(extraHostName, BuildHostAlias(extraHostName, key));

        SecuritySummary sec = report.Core.Security;
        string joinName = ExtractJoinDomainName(sec.JoinStatusText);
        // The Windows default workgroup name identifies nobody and is useful for diagnostics.
        if (!joinName.Equals(DefaultWorkgroupName, StringComparison.OrdinalIgnoreCase))
        {
            Add(joinName, MaskedToken);
        }

        Add(sec.WorkplaceTenantName, MaskedToken);

        // Handover organization and department name the company just like the domain does (SL-040).
        Add(report.Handover?.OrganizationName, MaskedToken);
        Add(report.Handover?.Department, MaskedToken);
        Add(report.Handover?.DeliveryLocation, MaskedToken);

        // Notes such as "handed to <name>, tag <number>" repeat what the other handover fields hide.
        Add(report.Handover?.AssignedTo, MaskedToken);
        Add(report.Handover?.TechnicianName, MaskedToken);
        Add(report.Handover?.AssetTag, MaskedToken);

        foreach (string? account in new[] { report.TargetUser, report.Core.ActiveUser })
        {
            if (string.IsNullOrWhiteSpace(account)) continue;
            Add(account, MaskUser(account));

            int slash = account.IndexOf('\\');
            string prefix = slash > 0 ? account[..slash].Trim() : string.Empty;
            // A local account prefix is the computer name: keep the alias so the text stays consistent.
            if (!BuiltInAccountNames.Contains(prefix))
            {
                Add(prefix, tokens.TryGetValue(prefix, out string? existing) ? existing : MaskedToken);
            }

            // Event messages often name the account without its domain ("user <name> logged on").
            string shortName = account[(slash + 1)..];
            int at = shortName.IndexOf('@');
            if (at > 0) shortName = shortName[..at];
            if (!BuiltInAccountNames.Contains(shortName.Trim())) Add(shortName, MaskedToken);
        }

        // Longest first, so "corp.example.local" is replaced before a shorter "CORP" prefix.
        return tokens.OrderByDescending(t => t.Key.Length).ToList();
    }

    /// <summary>
    /// Leaves out department, location and asset tag values that are one everyday word or a short number. In text
    /// written by Windows or a driver they are far more likely part of a device name ("Intel Network Adapter").
    /// </summary>
    private static List<KeyValuePair<string, string>> WithoutEverydayWords(
        IReadOnlyList<KeyValuePair<string, string>> tokens, CorporateHandoverMetadata? handover)
    {
        var everyday = new[] { handover?.Department, handover?.DeliveryLocation, handover?.AssetTag }
            .Select(v => (v ?? string.Empty).Trim())
            .Where(v => v.All(char.IsLetter) || (v.Length <= 4 && v.All(char.IsDigit)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        // The same word as organization, person or domain name is still hidden.
        everyday.ExceptWith(new[] { handover?.OrganizationName, handover?.AssignedTo, handover?.TechnicianName }
            .Select(v => (v ?? string.Empty).Trim()));
        return tokens.Where(t => !everyday.Contains(t.Key)).ToList();
    }

    /// <summary>
    /// Four-part version numbers the report itself lists (BIOS, graphics driver). They look like IPv4 addresses, so
    /// they are kept only when the same value is not also an address in the report.
    /// </summary>
    private static HashSet<string> KnownVersions(FullDeviceReport report)
    {
        CoreInventoryData c = report.Core;
        var versions = c.Gpus.SelectMany(g => new[] { g.DriverVersion, g.WddmDriverVersion })
            .Append(c.BiosVersion)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v.Trim())
            .ToHashSet(StringComparer.Ordinal);

        IEnumerable<string?> addresses = c.NetworkAdapters
            .SelectMany(n => new[] { n.IpAddresses, n.Ipv4Addresses, n.DefaultGateway, n.DnsServers })
            .Append(report.Telemetry?.TestedGateway)
            .Append(report.Telemetry?.TestedDnsServer);
        foreach (string list in addresses.OfType<string>())
        {
            foreach (Match m in Ipv4Regex().Matches(list)) versions.Remove(m.Value);
        }

        return versions;
    }

    /// <summary>
    /// Replaces whole-token, case-insensitive occurrences of organization identifiers in free text.
    /// Identifiers shorter than 3 characters are only replaced when they are the entire value.
    /// </summary>
    private static string ReplaceIdentityTokens(string? value, IReadOnlyList<KeyValuePair<string, string>>? tokens)
    {
        if (string.IsNullOrEmpty(value) || tokens is null || tokens.Count == 0) return value ?? string.Empty;

        string result = value;
        foreach (KeyValuePair<string, string> token in tokens)
        {
            if (string.Equals(result.Trim(), token.Key, StringComparison.OrdinalIgnoreCase))
            {
                return token.Value;
            }

            if (token.Key.Length < MinFreeTextIdentifierLength) continue;

            result = ReplaceWholeToken(result, token.Key, token.Value);
        }

        return result;
    }

    private static string ReplaceWholeToken(string text, string token, string replacement) =>
        Regex.Replace(text, $"(?<![A-Za-z0-9]){Regex.Escape(token)}(?![A-Za-z0-9])", _ => replacement,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

    public static string MaskIdentifierIfReal(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? string.Empty;
        string trimmed = value.Trim();
        // Preserve multi-word localized status strings like "Not provided by device" or "Cihaz tarafından sağlanmadı"
        // while a serial or asset number that happens to contain a space ("PF 4X90") is still masked.
        if (trimmed.Contains(' ') && !trimmed.Any(char.IsDigit)) return value;
        return MaskIdentifier(trimmed);
    }

    public static string MaskIdentifier(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? string.Empty;
        string trimmed = value.Trim();
        if (trimmed.Length < MinPartlyShownLength) return "****";
        return $"{trimmed[..2]}{new string('*', Math.Min(8, trimmed.Length - 4))}{trimmed[^2..]}";
    }

    public static string MaskUuid(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? string.Empty;
        string trimmed = value.Trim();
        if (trimmed.Length < 12) return "****";
        return $"{trimmed[..4]}****-****-****-****-********{trimmed[^4..]}";
    }

    public static string MaskUser(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? string.Empty;
        // The account prefix is a domain (NetBIOS) name or, for local accounts, the computer name itself,
        // so it is redacted together with the account name.
        return value.Contains('\\') ? @"***\***" : MaskedToken;
    }

    public static string MaskMac(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? string.Empty;
        string[] parts = value.Split(':', '-');
        if (parts.Length != 6) return "**:**:**:**:**:**";
        char sep = value.Contains('-') ? '-' : ':';
        return $"{parts[0]}{sep}{parts[1]}{sep}**{sep}**{sep}**{sep}{parts[5]}";
    }

    public static string MaskIpList(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? string.Empty;
        string masked = Ipv4Regex().Replace(value, m => MaskIpv4(m.Value));
        masked = Ipv6Regex().Replace(masked, m => MaskIpv6(m.Value));
        return masked;
    }

    /// <summary>
    /// Keeps only the first octet (e.g. 10.50.4.42 -> 10.*.*.*): enough to tell private, public and link-local
    /// ranges apart in a support case without revealing the organization's subnet layout (SL-030).
    /// </summary>
    public static string MaskIpv4(string ip)
    {
        string[] octets = ip.Split('.');
        if (octets.Length != 4) return "*.*.*.*";
        return $"{octets[0]}.*.*.*";
    }

    public static string MaskIpv6(string ip)
    {
        if (string.IsNullOrWhiteSpace(ip)) return string.Empty;
        int zoneIdx = ip.IndexOf('%');
        string core = zoneIdx >= 0 ? ip[..zoneIdx] : ip;
        string[] parts = core.Split(':');
        if (parts.Length < 3) return "****::****";
        // Keep only the first group (e.g. fe80, fd12, 2001): the second group of a global address can
        // identify the organization's allocated prefix (SL-030).
        return string.IsNullOrEmpty(parts[0])
            ? "::****"
            : $"{parts[0]}:****:****";
    }

    /// <summary>
    /// Preserves hardware class and VID/PID prefix of a PnP/USB DeviceID while redacting the unique instance/serial tail.
    /// Example: USB\VID_046D&amp;PID_C539\5&amp;1A2B3C4D -> USB\VID_046D&amp;PID_C539\****
    /// </summary>
    public static string MaskDeviceId(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return deviceId ?? string.Empty;
        string[] parts = deviceId.Split('\\');
        if (parts.Length >= 3)
        {
            // "BTHENUM\DEV_001122334455\..." carries the Bluetooth address of the device.
            string hardwareId = BluetoothAddressRegex().Replace(parts[1], "$1****");
            return $"{parts[0]}\\{hardwareId}\\****";
        }

        return MaskIdentifier(deviceId);
    }

    public static string MaskUserProfilePaths(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? string.Empty;
        return UserProfilePathRegex().Replace(value, "$1***");
    }

    public static string MaskFreeText(
        string? value,
        string? rawUser = null,
        string? maskedUser = null,
        string? rawSerial = null,
        string? maskedSerial = null,
        IReadOnlySet<string>? knownVersions = null)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? string.Empty;

        // Paths first: a server given by its address must still look like a server when the share is replaced.
        string result = MaskUserProfilePaths(value);
        result = NetworkPathRegex().Replace(result, @"\\***\***");
        result = EmailRegex().Replace(result, MaskedToken);
        result = MacRegex().Replace(result, m => MaskMac(m.Value));
        result = FreeTextIpv4Regex().Replace(result, m => knownVersions?.Contains(m.Value) == true ? m.Value : MaskIpv4(m.Value));
        result = Ipv6Regex().Replace(result, m => MaskIpv6(m.Value));
        result = UuidRegex().Replace(result, m => MaskUuid(m.Value));

        if (!string.IsNullOrWhiteSpace(rawUser) && rawUser.Length >= 3 && !string.IsNullOrWhiteSpace(maskedUser))
        {
            result = ReplaceWholeToken(result, rawUser, maskedUser);
            int slash = rawUser.IndexOf('\\');
            if (slash >= 0 && slash + 1 < rawUser.Length)
            {
                string shortUser = rawUser[(slash + 1)..];
                if (shortUser.Length >= 4)
                {
                    result = result.Replace($"\\{shortUser}", "\\***", StringComparison.OrdinalIgnoreCase);
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(rawSerial) && rawSerial.Length >= 5 && !rawSerial.Contains(' ') && !string.IsNullOrWhiteSpace(maskedSerial))
        {
            result = result.Replace(rawSerial, maskedSerial, StringComparison.OrdinalIgnoreCase);
        }

        return result;
    }

    [GeneratedRegex(@"(DEV_)[0-9A-Fa-f]{12}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BluetoothAddressRegex();

    // Server and share (or printer queue) names, for example \\PRINTSRV\Finance; not \\?\ or \\.\ device paths.
    [GeneratedRegex(@"(?<![\\\w])\\\\[A-Za-z0-9_][A-Za-z0-9_.-]*\\[^\\/:*?""<>|\r\n,;]+")]
    private static partial Regex NetworkPathRegex();

    [GeneratedRegex(@"\b(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b")]
    private static partial Regex MacRegex();

    [GeneratedRegex(@"\b(?:\d{1,3}\.){3}\d{1,3}\b")]
    private static partial Regex Ipv4Regex();

    // In running text, four numbers can also be a version: not one after the word "version", with a part above 255,
    // or inside a longer dotted number.
    [GeneratedRegex(@"(?<!\d\.)(?<!\b(?:version|ver|sürüm|sürümü)[ .:=]{1,3})\b(?:(?:25[0-5]|2[0-4]\d|[01]?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|[01]?\d?\d)\b(?!\.\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FreeTextIpv4Regex();

    [GeneratedRegex(@"(?<![\p{L}\p{N}._%+-])(?>[\p{L}\p{N}._%+-]+)@[\p{L}\p{N}-]+(?:\.[\p{L}\p{N}-]+)+")]
    private static partial Regex EmailRegex();

    // Full IPv6 literals have eight groups; shorter ones contain "::". A time such as 14:32:05 is neither.
    [GeneratedRegex(@"(?<![0-9A-Za-z:])(?:(?:[0-9A-Fa-f]{1,4}:){7}[0-9A-Fa-f]{1,4}|(?:[0-9A-Fa-f]{1,4}:){1,6}:(?:[0-9A-Fa-f]{1,4}(?::[0-9A-Fa-f]{1,4})*)?|::(?:[0-9A-Fa-f]{1,4}:){0,5}[0-9A-Fa-f]{1,4})(?![0-9A-Za-z:])(?:%[0-9A-Za-z._-]+)?")]
    private static partial Regex Ipv6Regex();

    [GeneratedRegex(@"\b[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\b")]
    private static partial Regex UuidRegex();

    [GeneratedRegex(@"\(([^()]+)\)")]
    private static partial Regex JoinDomainRegex();

    // "C:\Users\<name>", "C:/Users/<name>", doubled backslashes and "\Device\HarddiskVolume3\Users\<name>".
    [GeneratedRegex(@"((?:[A-Za-z]:[\\/]+|\\)Users[\\/]+)[^\\/:*?""<>|\r\n]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UserProfilePathRegex();
}
