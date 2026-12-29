namespace ITDeviceReporting.Security;

/// <summary>The folders of one Windows account. Empty when Windows did not say where a folder is.</summary>
public sealed record AccountFolders(string Profile, string Documents = "", string Desktop = "");

/// <summary>
/// Where reports go when the program runs under another account than the person at the computer, for example after an
/// administrator password was typed. Reports in the profile of the administrator cannot be opened by that person.
/// </summary>
public static class ReportFolderRules
{
    /// <summary>The folder below Documents. The name keeps the one of the first versions, so existing reports are found.</summary>
    public static string ReportsBelow(string folder) => Path.Combine(folder, "IT Device Reporting", "Reports");

    /// <summary>Report folders of an account, best one first. The profile itself is the way out for unreachable network folders.</summary>
    public static IReadOnlyList<string> Candidates(AccountFolders account)
    {
        ArgumentNullException.ThrowIfNull(account);
        return new[] { account.Documents, account.Desktop, account.Profile }
            .Where(folder => !string.IsNullOrWhiteSpace(folder) && Path.IsPathFullyQualified(folder))
            .Select(ReportsBelow)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// True when the saved folder may be used. The settings belong to the account that runs the program, so under another
    /// account they can name a folder in the profile of the administrator or of the person helped before.
    /// </summary>
    public static bool IsSavedFolderFor(string? savedFolder, AccountFolders sessionUser, AccountFolders processAccount)
    {
        ArgumentNullException.ThrowIfNull(sessionUser);
        ArgumentNullException.ThrowIfNull(processAccount);
        if (string.IsNullOrWhiteSpace(savedFolder) || !Path.IsPathFullyQualified(savedFolder)) return false;
        if (IsSameOrBelow(savedFolder, sessionUser.Profile)) return true;
        if (IsSameOrBelow(savedFolder, processAccount.Profile)) return false;
        if (Candidates(processAccount).Any(own => IsSameOrBelow(savedFolder, own))) return false;

        string? profiles = string.IsNullOrWhiteSpace(sessionUser.Profile) ? null : Path.GetDirectoryName(Path.GetFullPath(sessionUser.Profile));
        return profiles is null
            || !IsSameOrBelow(savedFolder, profiles)
            || IsSameOrBelow(savedFolder, Path.Combine(profiles, "Public"));
    }

    /// <summary>
    /// True for a folder of Windows, of programs or of somebody else. A person can point Documents to any place, and an
    /// elevated program could write there although that person cannot.
    /// </summary>
    public static bool IsPlaceOfOthers(string folder, string profile, IEnumerable<string> systemFolders)
    {
        ArgumentNullException.ThrowIfNull(systemFolders);
        if (IsSameOrBelow(folder, profile)) return false;
        string? profiles = string.IsNullOrWhiteSpace(profile) ? null : Path.GetDirectoryName(Path.GetFullPath(profile));
        return IsSameOrBelow(folder, profiles) || systemFolders.Any(system => IsSameOrBelow(folder, system));
    }

    public static bool IsSameOrBelow(string? path, string? folder)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(folder)) return false;
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        return full.Equals(root, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Fills in the variables of a folder from the registry of another account. The variables of this process would lead
    /// back to the administrator, so a name that is not in <paramref name="variables"/> makes the folder unknown (empty).
    /// </summary>
    public static string ExpandFolder(string? value, IReadOnlyDictionary<string, string> variables)
    {
        ArgumentNullException.ThrowIfNull(variables);
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;

        string text = value.Trim();
        for (int start = text.IndexOf('%'); start >= 0; start = text.IndexOf('%'))
        {
            int end = text.IndexOf('%', start + 1);
            if (end < 0) return string.Empty;
            if (!variables.TryGetValue(text[(start + 1)..end], out string? replacement) || replacement.Contains('%')) return string.Empty;
            text = text[..start] + replacement + text[(end + 1)..];
        }

        return Path.IsPathFullyQualified(text) ? Path.GetFullPath(text) : string.Empty;
    }
}
