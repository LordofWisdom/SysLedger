using System.Security.Cryptography;
using System.Text;

namespace ITDeviceReporting.Security;

/// <summary>
/// Provides the per-installation secret used to derive deterministic, non-reversible aliases for
/// masked reports (for example HOST-1A2B3C instead of the real computer name).
/// The key never leaves the machine and is never written into a report. Because it is random,
/// guessable names such as ACME-FIN-LT-0042 cannot be recovered from an alias by dictionary lookup.
/// </summary>
public static class MaskAliasKeyStore
{
    public const int KeySizeBytes = 32;
    private const string KeyFileName = "mask-alias.key";

    /// <summary>
    /// Returns the stored key from <paramref name="directory"/> (default: %LocalAppData%\ITDeviceReporting),
    /// creating it on first use. If the key cannot be read or persisted, an in-memory random key is returned
    /// so masking still works; aliases are then stable only for the current run.
    /// </summary>
    public static byte[] GetOrCreate(string? directory = null)
    {
        try
        {
            string dir = string.IsNullOrWhiteSpace(directory)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ITDeviceReporting")
                : directory;
            string path = Path.Combine(dir, KeyFileName);

            if (TryRead(path, out byte[] existing))
            {
                return existing;
            }

            Directory.CreateDirectory(dir);
            byte[] key = RandomNumberGenerator.GetBytes(KeySizeBytes);
            PathSecurity.AtomicWriteAllText(path, Convert.ToBase64String(key), Encoding.ASCII);
            return TryRead(path, out byte[] persisted) ? persisted : key;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException)
        {
            return RandomNumberGenerator.GetBytes(KeySizeBytes);
        }
    }

    private static bool TryRead(string path, out byte[] key)
    {
        key = [];
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            byte[] decoded = Convert.FromBase64String(File.ReadAllText(path, Encoding.ASCII).Trim());
            if (decoded.Length != KeySizeBytes)
            {
                return false;
            }

            key = decoded;
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
