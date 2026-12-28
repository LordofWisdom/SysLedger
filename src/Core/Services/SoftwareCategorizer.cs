using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.Core.Services;

/// <summary>
/// Deterministic, extensible rule-based software categorizer and inventory aggregator.
/// Classifies Windows Uninstall entries into standardized enterprise IT categories.
/// </summary>
public static class SoftwareCategorizer
{
    public const string CatOperatingSystem = "Operating System";
    public const string CatSecurity = "Security / Antivirus";
    public const string CatOffice = "Office & Productivity";
    public const string CatDevelopment = "Development Tools";
    public const string CatRemoteAccess = "Remote Access";
    public const string CatNetworkTools = "Network Tools";
    public const string CatDriversUtilities = "Drivers & Utilities";
    public const string CatDatabase = "Database";
    public const string CatVirtualization = "Virtualization";
    public const string CatBrowsers = "Browsers";
    public const string CatOther = "Other";

    public static readonly IReadOnlyList<string> StandardCategories =
    [
        CatOperatingSystem,
        CatSecurity,
        CatOffice,
        CatDevelopment,
        CatRemoteAccess,
        CatNetworkTools,
        CatDriversUtilities,
        CatDatabase,
        CatVirtualization,
        CatBrowsers,
        CatOther
    ];

    /// <summary>The category in the language of the report. JSON, filters and rules keep the English value.</summary>
    public static string DisplayCategory(string category, ILocalizer loc)
    {
        ArgumentNullException.ThrowIfNull(loc);
        string? key = category switch
        {
            CatOperatingSystem => "software.category.operatingSystem",
            CatSecurity => "software.category.security",
            CatOffice => "software.category.office",
            CatDevelopment => "software.category.development",
            CatRemoteAccess => "software.category.remoteAccess",
            CatNetworkTools => "software.category.networkTools",
            CatDriversUtilities => "software.category.driversUtilities",
            CatDatabase => "software.category.database",
            CatVirtualization => "software.category.virtualization",
            CatBrowsers => "software.category.browsers",
            CatOther => "software.category.other",
            _ => null
        };
        return key is null ? category : loc.Get(key);
    }

    /// <summary>
    /// Category used by every report format: a stored category wins unless it is empty or the generic
    /// "Other" written by older versions / imported JSON, in which case the current rules are applied.
    /// </summary>
    public static string ResolveCategory(InstalledSoftwareInfo app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return string.IsNullOrWhiteSpace(app.Category) || app.Category.Equals(CatOther, StringComparison.OrdinalIgnoreCase)
            ? Categorize(app.Name, app.Publisher)
            : app.Category;
    }

    /// <summary>Most frequent publishers (case-insensitive, trimmed), for the static report formats.</summary>
    public static List<(string Publisher, int Count)> TopPublishers(IEnumerable<InstalledSoftwareInfo> software, int take)
    {
        ArgumentNullException.ThrowIfNull(software);
        return software
            .Where(a => !string.IsNullOrWhiteSpace(a.Publisher))
            .GroupBy(a => a.Publisher.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => (Publisher: g.First().Publisher.Trim(), Count: g.Count()))
            .OrderByDescending(x => x.Count)
            .ThenBy(x => x.Publisher, StringComparer.OrdinalIgnoreCase)
            .Take(take)
            .ToList();
    }

    /// <summary>Maps x64/AMD64/ARM64 and x86 spellings (older reports, imported JSON) to "64-bit" / "32-bit".</summary>
    public static string NormalizeArchitecture(string? architecture)
    {
        string a = (architecture ?? string.Empty).Trim();
        return a.ToLowerInvariant() switch
        {
            "64-bit" or "64bit" or "x64" or "amd64" or "arm64" or "x86_64" or "x86-64" => "64-bit",
            "32-bit" or "32bit" or "x86" or "i386" or "i686" => "32-bit",
            _ => a
        };
    }

    public static string Categorize(string? name, string? publisher = null)
    {
        string n = (name ?? string.Empty).Trim();
        string p = (publisher ?? string.Empty).Trim();
        string combined = $"{n} {p}";
        if (string.IsNullOrWhiteSpace(combined)) return CatOther;

        // 1. Browsers
        if (ContainsAny(n,
            "Google Chrome", "Mozilla Firefox", "Microsoft Edge", "Brave", "Opera", "Vivaldi",
            "Tor Browser", "Chromium", "Waterfox", "Arc Browser", "Safari"))
        {
            if (!n.Contains("WebView2", StringComparison.OrdinalIgnoreCase) &&
                !n.Contains("Update Helper", StringComparison.OrdinalIgnoreCase))
            {
                return CatBrowsers;
            }
        }

        // 2. Security / Antivirus / EDR / Password Managers
        if (ContainsAny(combined,
            "Antivirus", "Endpoint Security", "Endpoint Protection", "CrowdStrike", "SentinelOne",
            "Kaspersky", "ESET", "Bitdefender", "Norton", "McAfee", "Sophos", "Trend Micro",
            "Malwarebytes", "Avast", "AVG ", "Defender", "Carbon Black", "Cortex XDR", "Trellix",
            "Symantec", "F-Secure", "Webroot", "Check Point", "KeePass", "1Password", "Bitwarden",
            "LastPass", "YubiKey", "Duo Authentication", "Okta Verify", "Sysinternals", "AppLocker",
            "Windows Security", "Zscaler", "Cyber Protect", "Acronis"))
        {
            return CatSecurity;
        }

        // 3. Remote Access & VPN Clients
        if (ContainsAny(combined,
            "TeamViewer", "AnyDesk", "RustDesk", "Remote Desktop", "mRemoteNG", "RDCMan",
            "VNC", "TightVNC", "RealVNC", "UltraVNC", "Splashtop", "LogMeIn", "ConnectWise",
            "ScreenConnect", "Bomgar", "BeyondTrust", "Citrix Workspace", "Citrix Receiver",
            "VMware Horizon", "Omnissa Horizon", "Parsec", "Chrome Remote Desktop", "GoToAssist",
            "OpenVPN", "WireGuard", "Cisco AnyConnect", "Cisco Secure Client", "GlobalProtect",
            "FortiClient", "Pulse Secure", "Ivanti Secure", "Tailscale", "ZeroTier", "NordVPN",
            "Proton VPN", "Mullvad", "Cloudflare WARP", "AWS VPN", "Azure VPN", "SonicWall NetExtender"))
        {
            return CatRemoteAccess;
        }

        // 4. Virtualization & Containers
        if (ContainsAny(combined,
            "VMware Workstation", "VMware Player", "VMware Tools", "VirtualBox", "Docker Desktop",
            "Docker ", "Podman", "Rancher Desktop", "Hyper-V", "QEMU", "Vagrant", "WSL",
            "Windows Subsystem for Linux", "Parallels", "Sandboxie", "Multipass", "Kubernetes",
            "Minikube", "Kind ", "Colima", "VirtIO"))
        {
            return CatVirtualization;
        }

        // 5. Database Engines & Clients
        if (ContainsAny(combined,
            "SQL Server", "PostgreSQL", "MySQL", "MariaDB", "MongoDB", "Oracle Database",
            "SQLite", "Redis", "RedisInsight", "DBeaver", "DataGrip", "pgAdmin", "HeidiSQL", "Azure Data Studio",
            "Navicat", "Toad ", "SSMS", "Management Studio", "ODBC Driver", "OLE DB Driver",
            "MySQL Workbench", "Compass", "InfluxDB", "Elasticsearch", "DuckDB"))
        {
            return CatDatabase;
        }

        // 6. Development Tools, SDKs & Runtimes
        if (ContainsAny(combined,
            "Visual Studio", "VS Code", "JetBrains", "IntelliJ", "PyCharm", "Rider", "WebStorm",
            "PhpStorm", "CLion", "Android Studio", "Eclipse", "NetBeans", "Sublime Text", "Notepad++",
            "Git ", "GitHub", "GitLab", "Sourcetree", "TortoiseGit", "TortoiseSVN", "Python ",
            "Node.js", "npm", "pnpm", "Yarn", ".NET SDK", ".NET Runtime", "ASP.NET Core",
            "Windows Desktop Runtime", "Visual C++", "JDK", "OpenJDK", "Java SE", "Temurin",
            "Adoptium", "Go Programming", "Rustup", "LLVM", "Clang", "CMake", "MSYS2", "MinGW",
            "Cygwin", "Postman", "Insomnia", "Swagger", "Cursor", "Windsurf", "PowerShell 7",
            "Windows SDK", "Windows Driver Kit", "WinDbg", "Build Tools", "LLVM", "Ruby", "PHP ",
            "Composer", "Gradle", "Maven", "Terraform", "Ansible", "Azure CLI", "AWS CLI", "gcloud",
            "kubectl", "Helm", "WinMerge", "Beyond Compare", "LINQPad", "Fiddler", "JetBrains"))
        {
            return CatDevelopment;
        }

        // 7. Network Tools & Analysis
        if (ContainsAny(combined,
            "Wireshark", "Npcap", "WinPcap", "Nmap", "PuTTY", "WinSCP", "FileZilla", "MobaXterm",
            "SecureCRT", "Tera Term", "SolarWinds", "Advanced IP Scanner", "Angry IP Scanner",
            "PingPlotter", "iPerf", "Fing", "PRTG", "NetCat", "OpenSSH", "cURL", "WinMTR",
            "Charles Proxy", "mitmproxy", "Acrylic DNS", "Acrylic Wi-Fi", "inSSIDer"))
        {
            return CatNetworkTools;
        }

        // 8. Office & Productivity & Communication
        if (ContainsAny(combined,
            "Microsoft 365", "Microsoft Office", "Office ", "Word", "Excel", "PowerPoint",
            "Outlook", "OneNote", "OneDrive", "Microsoft Teams", "Teams Machine-Wide Installer", "LibreOffice", "OpenOffice",
            "WPS Office", "OnlyOffice", "Adobe Acrobat", "Acrobat Reader", "Foxit", "PDF-XChange",
            "Nitro PDF", "SumatraPDF", "Slack", "Zoom", "Webex", "Discord", "Notion", "Obsidian",
            "Evernote", "Trello", "Asana", "Jira", "Confluence", "Miro", "Figma", "Canva",
            "Grammarly", "Visio", "Project", "SharePoint", "Dropbox", "Google Drive", "Box Drive",
            "Thunderbird", "Photoshop", "Illustrator", "InDesign", "Creative Cloud", "AutoCAD"))
        {
            return CatOffice;
        }

        // 9. Drivers, Firmware & System Utilities
        if (ContainsAny(combined,
            "Driver", "Graphics", "NVIDIA", "GeForce", "AMD Software", "Radeon", "Intel(R) ",
            "Intel® ", "Realtek", "Synaptics", "ELAN", "Elantech", "Logitech", "Logi Options", "G HUB",
            "Razer ", "Corsair iCUE", "SteelSeries", "Dell Command", "Dell SupportAssist",
            "Lenovo Vantage", "Lenovo System", "HP Support Assistant", "HP ", "ASUS ", "MSI ",
            "Gigabyte", "Chipset", "Audio", "Bluetooth", "Wireless", "Wi-Fi", "Ethernet",
            "Thunderbolt", "DisplayLink", "Printer", "Scanner", "Epson", "Canon", "Brother",
            "Ricoh", "Lexmark", "Kyocera", "Xerox", "Konica Minolta",
            "7-Zip", "WinRAR", "PeaZip", "PowerToys", "Everything", "CCleaner", "HWiNFO",
            "CPU-Z", "GPU-Z", "CrystalDisk", "Rufus", "Ventoy", "BalenaEtcher", "SysLedger",
            "WebView2 Runtime", "DirectX", "Vulkan", "OpenAL", "PhysX", "Samsung Magician",
            "WD Dashboard", "Crucial Storage", "Kingston SSD", "Firmware", "BIOS"))
        {
            return CatDriversUtilities;
        }

        // 10. Operating System Components & Microsoft Platform Services
        if (ContainsAny(combined,
            "Windows ", "Microsoft Update", "Update Health Tools", "PC Health Check",
            "Microsoft Edge WebView2", "App Installer", "Winget", "Windows Terminal",
            "Windows Backup", "Microsoft Store", "Cortana", "Copilot", "Power Automate"))
        {
            return CatOperatingSystem;
        }

        return CatOther;
    }

    public static SoftwareInventorySummary BuildSummary(IReadOnlyList<InstalledSoftwareInfo> software)
    {
        var summary = new SoftwareInventorySummary
        {
            TotalCount = software.Count,
            UniquePublisherCount = software
                .Where(a => !string.IsNullOrWhiteSpace(a.Publisher))
                .Select(a => a.Publisher.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count(),
            WithVersionCount = software.Count(a => !string.IsNullOrWhiteSpace(a.Version)),
            Count64Bit = software.Count(a => NormalizeArchitecture(a.Architecture) == "64-bit"),
            Count32Bit = software.Count(a => NormalizeArchitecture(a.Architecture) == "32-bit"),
            CountUnknownArch = software.Count(a => string.IsNullOrWhiteSpace(a.Architecture)),
            SystemScopeCount = software.Count(a => !a.Scope.Equals("User", StringComparison.OrdinalIgnoreCase)),
            UserScopeCount = software.Count(a => a.Scope.Equals("User", StringComparison.OrdinalIgnoreCase))
        };

        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (InstalledSoftwareInfo app in software)
        {
            // Same fallback as the report tables so category statistics always match the per-row category column
            string cat = ResolveCategory(app);
            counts[cat] = counts.TryGetValue(cat, out int existing) ? existing + 1 : 1;
        }

        summary.CategoryCounts = counts
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);

        return summary;
    }

    /// <summary>Short product names that are also part of other words, for example "Word" in "Swordfish".</summary>
    private static readonly HashSet<string> WholeWords = new(StringComparer.Ordinal)
    {
        "Word", "Excel", "Visio", "Project", "Opera", "Fing", "ESET", "Canon", "Miro", "Helm", "Rider", "ELAN",
        "HP ", "MSI ", "Git ", "Kind ", "Redis"
    };

    private static bool ContainsAny(string haystack, params string[] needles)
    {
        foreach (string needle in needles)
        {
            if (WholeWords.Contains(needle) ? ContainsWord(haystack, needle) : haystack.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private static bool ContainsWord(string haystack, string word)
    {
        for (int i = haystack.IndexOf(word, StringComparison.OrdinalIgnoreCase); i >= 0; i = haystack.IndexOf(word, i + 1, StringComparison.OrdinalIgnoreCase))
        {
            int end = i + word.Length;
            bool starts = i == 0 || !char.IsLetterOrDigit(haystack[i - 1]);
            bool ends = word[^1] == ' ' || end == haystack.Length || !char.IsLetter(haystack[end]); // "Word2016" is Word
            if (starts && ends) return true;
        }
        return false;
    }
}
