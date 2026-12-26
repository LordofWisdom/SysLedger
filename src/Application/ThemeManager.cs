using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ITDeviceReporting.App;

public enum AppTheme
{
    Light = 0,
    Dark = 1
}

/// <summary>
/// Extensible theme manager supporting instant runtime Light/Dark theme switching across all open WPF windows,
/// including native Windows 10/11 Immersive Dark Title Bars via DwmSetWindowAttribute.
/// Report HTML/PDF exports remain print-friendly Light style independent of the application UI theme.
/// </summary>
public static partial class ThemeManager
{
    private const string LightUri = "pack://application:,,,/SysLedger;component/Themes/LightTheme.xaml";
    private const string DarkUri = "pack://application:,,,/SysLedger;component/Themes/DarkTheme.xaml";
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaUseImmersiveDarkModeLegacy = 19;

    public static AppTheme CurrentTheme { get; private set; } = AppTheme.Light;

    public static event Action<AppTheme>? ThemeChanged;

    public static AppTheme Parse(string? value)
    {
        if (!string.IsNullOrWhiteSpace(value) && value.Equals("Dark", StringComparison.OrdinalIgnoreCase))
        {
            return AppTheme.Dark;
        }

        return AppTheme.Light;
    }

    public static void Apply(AppTheme theme)
    {
        CurrentTheme = theme;
        if (System.Windows.Application.Current is null)
        {
            return;
        }

        var dictUri = new Uri(theme == AppTheme.Dark ? DarkUri : LightUri, UriKind.Absolute);
        var newDict = new ResourceDictionary { Source = dictUri };

        var merged = System.Windows.Application.Current.Resources.MergedDictionaries;
        ResourceDictionary? existingTheme = merged.FirstOrDefault(d =>
            d.Source is not null &&
            (d.Source.OriginalString.EndsWith("Themes/LightTheme.xaml", StringComparison.OrdinalIgnoreCase) ||
             d.Source.OriginalString.EndsWith("Themes/DarkTheme.xaml", StringComparison.OrdinalIgnoreCase)));

        if (existingTheme is not null)
        {
            int idx = merged.IndexOf(existingTheme);
            merged[idx] = newDict;
        }
        else
        {
            merged.Insert(0, newDict);
        }

        // Update native Windows title bars on every open window immediately
        foreach (Window win in System.Windows.Application.Current.Windows)
        {
            ApplyTitleBarTheme(win, theme);
        }

        ThemeChanged?.Invoke(theme);
    }

    public static AppTheme Toggle()
    {
        AppTheme next = CurrentTheme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
        Apply(next);
        return next;
    }

    /// <summary>
    /// Hooks a WPF window so its native Windows title bar automatically matches the active Light/Dark theme.
    /// </summary>
    public static void AttachTitleBarTheme(Window window)
    {
        window.SourceInitialized += (_, _) => ApplyTitleBarTheme(window, CurrentTheme);
        if (PresentationSource.FromVisual(window) is not null)
        {
            ApplyTitleBarTheme(window, CurrentTheme);
        }
    }

    public static void ApplyTitleBarTheme(Window window, AppTheme theme)
    {
        try
        {
            nint hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == 0) return;

            int useDark = theme == AppTheme.Dark ? 1 : 0;
            int hr = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref useDark, sizeof(int));
            if (hr != 0)
            {
                _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkModeLegacy, ref useDark, sizeof(int));
            }

            // Windows 11: the title bar continues the toolbar below it. Windows 10 ignores this attribute.
            if (window.TryFindResource("HeaderBgBrush") is System.Windows.Media.SolidColorBrush header)
            {
                int captionColor = header.Color.R | (header.Color.G << 8) | (header.Color.B << 16);
                _ = DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref captionColor, sizeof(int));
            }
        }
        catch
        {
            // Ignore on older OS builds without DWM dark title bar support
        }
    }

#pragma warning disable SYSLIB1054
    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int attrValue, int attrSize);
#pragma warning restore SYSLIB1054
}
