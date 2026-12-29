using System.Runtime.InteropServices;
using System.Security.Principal;
using ITDeviceReporting.Security;
using Microsoft.Win32;

namespace ITDeviceReporting.DataCollection;

/// <summary>
/// The person signed in to this Windows session. When a standard user starts the program as administrator, Windows runs
/// it under the account whose password was typed; name, folders and registry of the process then belong to that account.
/// Everything here is read only, and nobody is impersonated.
/// </summary>
public sealed class SessionUser
{
    private const int CurrentSession = -1;
    private const int ActiveState = 0;
    private const int WtsUserName = 5;
    private const int WtsDomainName = 7;
    private const string ProfileListPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList";
    private const string SessionDataPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\LogonUI\SessionData";

    private static readonly Lazy<SessionUser> Detected = new(Detect);

    public static SessionUser Current => Detected.Value;

    /// <summary>True when the program runs under another account than the one signed in to the session.</summary>
    public bool IsOtherAccount { get; private init; }

    /// <summary>True for Intune, SCCM and scheduled tasks: the program runs as Windows itself and nobody sits at the computer.</summary>
    public bool IsServiceAccount { get; private init; }

    /// <summary>DOMAIN\name of the person at the computer.</summary>
    public string DisplayName { get; private init; } = string.Empty;

    /// <summary>Empty when Windows did not tell which account it is.</summary>
    public string Sid { get; private init; } = string.Empty;

    public AccountFolders Folders { get; private init; } = new(string.Empty);

    /// <summary>Opens the registry of the person, or null when another account runs the program and it cannot be read.</summary>
    public RegistryKey? OpenRegistry(string subKeyPath, RegistryView view = RegistryView.Default)
    {
        if (!IsOtherAccount)
        {
            using RegistryKey own = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, view);
            return own.OpenSubKey(subKeyPath);
        }

        if (Sid.Length == 0) return null;
        using RegistryKey users = RegistryKey.OpenBaseKey(RegistryHive.Users, view);
        return users.OpenSubKey($@"{Sid}\{subKeyPath}");
    }

    /// <summary>False when the registry of the person stays closed, so an empty answer means "unknown" and not "nothing there".</summary>
    public bool CanReadRegistry
    {
        get
        {
            if (!IsOtherAccount) return true;
            try
            {
                using RegistryKey? key = OpenRegistry("Software");
                return key is not null;
            }
            catch (Exception ex) when (IsExpected(ex))
            {
                return false;
            }
        }
    }

    private static SessionUser Detect()
    {
        string ownDomain = Environment.UserDomainName;
        string ownName = Environment.UserName;
        var own = new SessionUser
        {
            DisplayName = string.IsNullOrWhiteSpace(ownDomain) ? ownName : $"{ownDomain}\\{ownName}",
            Folders = OwnFolders(),
        };

        try
        {
            string name = QuerySession(CurrentSession, WtsUserName);
            string domain = QuerySession(CurrentSession, WtsDomainName);
            if (name.Length == 0) return DetectAtScreen(own);
            if (name.Equals(ownName, StringComparison.OrdinalIgnoreCase) && domain.Equals(ownDomain, StringComparison.OrdinalIgnoreCase)) return own;

            string sid = FindSid(domain, name);
            using WindowsIdentity process = WindowsIdentity.GetCurrent();
            if (sid.Length > 0 && sid.Equals(process.User?.Value, StringComparison.OrdinalIgnoreCase)) return own;

            return new SessionUser
            {
                IsOtherAccount = true,
                DisplayName = domain.Length == 0 ? name : $"{domain}\\{name}",
                Sid = sid,
                Folders = ReadFolders(sid),
            };
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            return own;
        }
    }

    /// <summary>
    /// The session of services (Intune, SCCM, scheduled tasks) has no person. The one at the screen is named in the report
    /// and that person's programs are read, but nothing is written into that profile: the folders stay empty, so reports go to
    /// the folder in the arguments or to the own one.
    /// </summary>
    private static SessionUser DetectAtScreen(SessionUser own)
    {
        (string domain, string name) = PersonAtScreen(ActiveSessions());
        using WindowsIdentity process = WindowsIdentity.GetCurrent();
        return name.Length == 0
            ? new SessionUser { DisplayName = own.DisplayName, Folders = own.Folders, IsServiceAccount = process.IsSystem }
            : new SessionUser { IsOtherAccount = true, DisplayName = domain.Length == 0 ? name : $"{domain}\\{name}", Sid = FindSid(domain, name) };
    }

    /// <summary>
    /// The one at the screen of the computer, or the only one signed in from afar (Remote Desktop, virtual desktops). With
    /// several people from afar nobody can say whose report it is, so none is named.
    /// </summary>
    internal static (string Domain, string Name) PersonAtScreen(IReadOnlyList<(int Session, string Domain, string Name)> active)
    {
        uint screen = WTSGetActiveConsoleSessionId();
        foreach ((int session, string domain, string name) in active)
        {
            if (session == screen || active.Count == 1) return (domain, name);
        }

        return (string.Empty, string.Empty);
    }

    /// <summary>Sessions that somebody uses right now.</summary>
    internal static List<(int Session, string Domain, string Name)> ActiveSessions()
    {
        var active = new List<(int Session, string Domain, string Name)>();
        if (!WTSEnumerateSessionsW(IntPtr.Zero, 0, 1, out IntPtr buffer, out int count)) return active;
        try
        {
            for (int i = 0; i < count; i++)
            {
                SessionInfo session = Marshal.PtrToStructure<SessionInfo>(buffer + (i * Marshal.SizeOf<SessionInfo>()));
                string name = session.State == ActiveState ? QuerySession(session.Id, WtsUserName) : string.Empty;
                if (name.Length > 0) active.Add((session.Id, QuerySession(session.Id, WtsDomainName), name));
            }
        }
        finally
        {
            WTSFreeMemory(buffer);
        }

        return active;
    }

    /// <summary>Where the folders should be. Whether they can be reached is asked later, because that can take long on a server.</summary>
    internal static AccountFolders OwnFolders() => new(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify),
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.DoNotVerify),
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolderOption.DoNotVerify));

    /// <summary>
    /// The list of the sign-in screen, then the loaded registry of the person, which names its owner. That works for local,
    /// domain and Entra ID accounts without asking a domain controller, which may be out of reach and would make the start
    /// wait. The list comes first: only Windows writes it, while everybody can write another name into the own registry.
    /// </summary>
    internal static string FindSid(string domain, string name)
    {
        try
        {
            using RegistryKey? sessions = Registry.LocalMachine.OpenSubKey(SessionDataPath);
            foreach (string id in sessions?.GetSubKeyNames() ?? [])
            {
                using RegistryKey? session = sessions!.OpenSubKey(id);
                string[] account = (session?.GetValue("LoggedOnSAMUser") as string ?? string.Empty).Split('\\', 2);
                if (account.Length == 2 && IsAccount(account[0], account[1], domain, name) && session!.GetValue("LoggedOnUserSID") is string sid) return sid;
            }
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            // The registry of the person is next
        }

        foreach (string sid in Registry.Users.GetSubKeyNames())
        {
            if (!sid.StartsWith("S-1-", StringComparison.Ordinal) || sid.EndsWith("_Classes", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                using RegistryKey? session = Registry.Users.OpenSubKey($@"{sid}\Volatile Environment");
                if (IsAccount(session?.GetValue("USERDOMAIN") as string, session?.GetValue("USERNAME") as string, domain, name)) return sid;
            }
            catch (Exception ex) when (IsExpected(ex))
            {
                // The registry of an account this process may not read
            }
        }

        try
        {
            return new NTAccount(domain, name).Translate(typeof(SecurityIdentifier)).Value;
        }
        catch (Exception ex) when (ex is IdentityNotMappedException || IsExpected(ex))
        {
            return string.Empty;
        }
    }

    private static bool IsAccount(string? foundDomain, string? foundName, string domain, string name) =>
        string.Equals(foundName, name, StringComparison.OrdinalIgnoreCase) && string.Equals(foundDomain, domain, StringComparison.OrdinalIgnoreCase);

    private static AccountFolders ReadFolders(string sid)
    {
        if (sid.Length == 0) return new AccountFolders(string.Empty);

        string profile = string.Empty;
        try
        {
            using RegistryKey? entry = Registry.LocalMachine.OpenSubKey($@"{ProfileListPath}\{sid}");
            // The path may contain %SystemDrive%, which is the same for every account
            profile = entry?.GetValue("ProfileImagePath") as string ?? string.Empty;
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            return new AccountFolders(string.Empty);
        }

        if (profile.Length == 0) return new AccountFolders(string.Empty);

        try
        {
            var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string shared in new[] { "SystemDrive", "SystemRoot", "COMPUTERNAME" })
            {
                if (Environment.GetEnvironmentVariable(shared) is { Length: > 0 } value) variables[shared] = value;
            }

            foreach (string source in new[] { "Environment", "Volatile Environment" })
            {
                using RegistryKey? key = Registry.Users.OpenSubKey($@"{sid}\{source}");
                foreach (string variable in key?.GetValueNames() ?? [])
                {
                    if (key!.GetValue(variable, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string value) variables[variable] = value;
                }
            }

            variables["USERPROFILE"] = profile;
            using RegistryKey? folders = Registry.Users.OpenSubKey($@"{sid}\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders");
            return new AccountFolders(
                profile,
                Folder(folders, "Personal", "Documents", profile, variables),
                Folder(folders, "Desktop", "Desktop", profile, variables));
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            return new AccountFolders(profile, Existing(Path.Combine(profile, "Documents")), Existing(Path.Combine(profile, "Desktop")));
        }
    }

    private static string Folder(RegistryKey? folders, string valueName, string usualName, string profile, Dictionary<string, string> variables)
    {
        string? raw = folders?.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        string known = Existing(ReportFolderRules.ExpandFolder(raw, variables));
        return known.Length > 0 ? known : Existing(Path.Combine(profile, usualName));
    }

    private static string Existing(string folder) => folder.Length > 0 && NetworkFolder.Exists(folder) ? folder : string.Empty;

    private static bool IsExpected(Exception ex) =>
        ex is UnauthorizedAccessException or IOException or System.Security.SecurityException or ArgumentException;

    private static string QuerySession(int session, int infoClass)
    {
        if (!WTSQuerySessionInformationW(IntPtr.Zero, session, infoClass, out IntPtr buffer, out _)) return string.Empty;
        try
        {
            return Marshal.PtrToStringUni(buffer)?.Trim() ?? string.Empty;
        }
        finally
        {
            WTSFreeMemory(buffer);
        }
    }

    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WTSQuerySessionInformationW(IntPtr server, int sessionId, int infoClass, out IntPtr buffer, out int bytesReturned);

    [StructLayout(LayoutKind.Sequential)]
    private struct SessionInfo
    {
        public int Id;
        public IntPtr Station;
        public int State;
    }

    [DllImport("wtsapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WTSEnumerateSessionsW(IntPtr server, int reserved, int version, out IntPtr sessions, out int count);

    [DllImport("kernel32.dll")]
    private static extern uint WTSGetActiveConsoleSessionId();

    [DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(IntPtr memory);
}
