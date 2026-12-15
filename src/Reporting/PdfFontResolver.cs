using System.Collections.Concurrent;
using PdfSharp.Fonts;

namespace ITDeviceReporting.Reporting;

/// <summary>
/// Thread-safe TrueType font resolver for PDFsharp 6.x that loads Unicode-complete
/// system fonts (Segoe UI / Arial / Tahoma / Consolas) for crisp Turkish and Latin glyphs
/// without requiring any external browser or runtime download.
/// </summary>
internal sealed class PdfFontResolver : IFontResolver
{
    public const string SansFamily = "SysBriefSans";
    public const string MonoFamily = "SysBriefMono";

    private static readonly object InitLock = new();
    private static bool _registered;

    private readonly ConcurrentDictionary<string, byte[]> _cache = new(StringComparer.OrdinalIgnoreCase);

    public static void EnsureRegistered()
    {
        if (_registered) return;
        lock (InitLock)
        {
            if (_registered) return;
            if (GlobalFontSettings.FontResolver is null)
            {
                GlobalFontSettings.FontResolver = new PdfFontResolver();
            }
            _registered = true;
        }
    }

    public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic)
    {
        bool isMono = familyName.Equals(MonoFamily, StringComparison.OrdinalIgnoreCase) ||
                      familyName.Contains("Consolas", StringComparison.OrdinalIgnoreCase) ||
                      familyName.Contains("Mono", StringComparison.OrdinalIgnoreCase);

        if (isMono)
        {
            string face = isBold ? "mono-bold" : "mono-regular";
            return new FontResolverInfo(face);
        }

        string sansFace = (isBold, isItalic) switch
        {
            (true, true) => "sans-bolditalic",
            (true, false) => "sans-bold",
            (false, true) => "sans-italic",
            _ => "sans-regular"
        };

        return new FontResolverInfo(sansFace);
    }

    public byte[]? GetFont(string faceName)
    {
        return _cache.GetOrAdd(faceName, LoadFontBytes);
    }

    private static byte[] LoadFontBytes(string faceName)
    {
        string[] candidates = faceName switch
        {
            "sans-bold" => ["segoeuib.ttf", "arialbd.ttf", "tahomabd.ttf", "calibrib.ttf", "DejaVuSans-Bold.ttf", "LiberationSans-Bold.ttf"],
            "sans-italic" => ["segoeuii.ttf", "ariali.ttf", "calibrii.ttf", "segoeui.ttf", "arial.ttf", "DejaVuSans-Oblique.ttf"],
            "sans-bolditalic" => ["segoeuiz.ttf", "arialbi.ttf", "calibriz.ttf", "segoeuib.ttf", "arialbd.ttf", "DejaVuSans-BoldOblique.ttf"],
            "mono-bold" => ["consolab.ttf", "courbd.ttf", "consola.ttf", "cour.ttf", "segoeuib.ttf", "arialbd.ttf"],
            "mono-regular" => ["consola.ttf", "cour.ttf", "lucon.ttf", "segoeui.ttf", "arial.ttf", "DejaVuSansMono.ttf"],
            _ => ["segoeui.ttf", "arial.ttf", "tahoma.ttf", "calibri.ttf", "DejaVuSans.ttf", "LiberationSans-Regular.ttf"]
        };

        List<string> searchDirs = [];
        string winFonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        if (!string.IsNullOrWhiteSpace(winFonts) && Directory.Exists(winFonts))
        {
            searchDirs.Add(winFonts);
        }

        string? winDir = Environment.GetEnvironmentVariable("WINDIR");
        if (!string.IsNullOrWhiteSpace(winDir))
        {
            string fallbackWinFonts = Path.Combine(winDir, "Fonts");
            if (Directory.Exists(fallbackWinFonts) && !searchDirs.Contains(fallbackWinFonts, StringComparer.OrdinalIgnoreCase))
            {
                searchDirs.Add(fallbackWinFonts);
            }
        }

        foreach (string dir in searchDirs)
        {
            foreach (string fileName in candidates)
            {
                string full = Path.Combine(dir, fileName);
                if (File.Exists(full))
                {
                    return File.ReadAllBytes(full);
                }
            }
        }

        // Last-resort recursive scan under Linux/non-standard font roots
        foreach (string linuxRoot in new[] { "/usr/share/fonts", "/usr/local/share/fonts" })
        {
            if (!Directory.Exists(linuxRoot)) continue;
            foreach (string fileName in candidates)
            {
                string? found = Directory.EnumerateFiles(linuxRoot, fileName, SearchOption.AllDirectories).FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(found))
                {
                    return File.ReadAllBytes(found);
                }
            }
        }

        throw new FileNotFoundException($"No compatible TrueType Unicode font was found in system Fonts directory for face '{faceName}'.");
    }
}
