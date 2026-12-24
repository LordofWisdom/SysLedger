using System.Buffers.Binary;
using ITDeviceReporting.Security;

namespace ITDeviceReporting.Reporting.Handover;

/// <summary>
/// Organization identity printed at the top of the standard handover form: a PNG prepared by the app when the user picks a logo.
/// </summary>
public sealed class HandoverBranding
{
    public byte[]? LogoPng { get; init; }
    public bool HasLogo => LogoPng is { Length: > 0 };
}

/// <summary>
/// Keeps the logo under %LocalAppData%\ITDeviceReporting\Branding. The user's original picture is never modified and
/// the files are never uploaded.
/// </summary>
public static class HandoverBrandingStore
{
    public const int MaxPngBytes = 5 * 1024 * 1024;
    public const int MaxPixels = 4000;
    private const string LogoName = "logo.png";

    /// <summary>Written by earlier builds; only deleted now.</summary>
    private const string OldWatermarkName = "logo-watermark.png";
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ITDeviceReporting", "Branding");

    public static void Save(byte[] logoPng, string? directory = null)
    {
        ArgumentNullException.ThrowIfNull(logoPng);
        if (!TryReadPngSize(logoPng, out _, out _))
        {
            throw new InvalidDataException("The logo is not a usable PNG image.");
        }

        string dir = directory ?? DefaultDirectory;
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(PathSecurity.SafeCombine(dir, LogoName), logoPng);
        string old = PathSecurity.SafeCombine(dir, OldWatermarkName);
        if (File.Exists(old)) File.Delete(old);
    }

    /// <summary>Returns the stored branding; missing or damaged files are treated as "no logo".</summary>
    public static HandoverBranding Load(string? directory = null)
    {
        string dir = directory ?? DefaultDirectory;
        byte[]? logo = ReadPng(Path.Combine(dir, LogoName));
        return logo is null
            ? new HandoverBranding()
            : new HandoverBranding { LogoPng = logo };
    }

    public static void Clear(string? directory = null)
    {
        string dir = directory ?? DefaultDirectory;
        foreach (string name in new[] { LogoName, OldWatermarkName })
        {
            string path = Path.Combine(dir, name);
            if (File.Exists(path)) File.Delete(path);
        }
    }

    /// <summary>Reads width and height from the PNG header without decoding the picture.</summary>
    public static bool TryReadPngSize(ReadOnlySpan<byte> png, out int width, out int height)
    {
        width = height = 0;
        if (png.Length is < 33 or > MaxPngBytes || !png[..8].SequenceEqual(PngSignature) || !png.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            return false;
        }

        width = BinaryPrimitives.ReadInt32BigEndian(png.Slice(16, 4));
        height = BinaryPrimitives.ReadInt32BigEndian(png.Slice(20, 4));
        return width is > 0 and <= MaxPixels && height is > 0 and <= MaxPixels;
    }

    private static byte[]? ReadPng(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > MaxPngBytes) return null;
            byte[] bytes = File.ReadAllBytes(path);
            return TryReadPngSize(bytes, out _, out _) ? bytes : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
