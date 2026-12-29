namespace ITDeviceReporting.Security;

/// <summary>
/// The folder with the settings, templates, logo, logs and mask key of the current user. The name keeps the one of
/// the first versions, so an update finds the existing data.
/// </summary>
public static class UserDataFolder
{
    /// <summary>Debug builds only: a different folder, so development and screenshots never touch the real settings.</summary>
    public const string DevelopmentVariable = "SYSLEDGER_DEV_DATA";

    public static string Root { get; private set; } = Resolve();

    /// <summary>For tests, so they never read or write the settings of the person at the computer.</summary>
    internal static void UseFolder(string folder) => Root = folder;

    private static string Resolve()
    {
#if DEBUG
        string? development = Environment.GetEnvironmentVariable(DevelopmentVariable);
        if (!string.IsNullOrWhiteSpace(development)) return Path.GetFullPath(development);
#endif
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ITDeviceReporting");
    }
}
