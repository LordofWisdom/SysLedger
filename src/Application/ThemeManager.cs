using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace ITDeviceReporting.App;

public enum AppTheme
{
    Light = 0,
    Dark = 1
}

/// <summary>
/// The colors of all open windows: light, dark, or the ones a person chose in the contrast themes of Windows, which
/// always win. The title bar continues the navy cover of the main window. Reports do not depend on the theme.
/// </summary>
public static partial class ThemeManager
{
    private const string Folder = "pack://application:,,,/SysLedger;component/Themes/";
    private const int DwmwaUseImmersiveDarkModeLegacy = 19;
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaDefaultColor = -1;
    private static bool _followsWindows;

    public static AppTheme CurrentTheme { get; private set; } = AppTheme.Light;

    /// <summary>For tests, which cannot switch the contrast theme of the person at the computer.</summary>
    internal static bool? HighContrastOverride { get; set; }

    public static bool IsHighContrast => HighContrastOverride ?? SystemParameters.HighContrast;

    public static event Action<AppTheme>? ThemeChanged;

    public static AppTheme Parse(string? value) =>
        string.Equals(value, "Dark", StringComparison.OrdinalIgnoreCase) ? AppTheme.Dark : AppTheme.Light;

    public static void Apply(AppTheme theme)
    {
        CurrentTheme = theme;
        if (System.Windows.Application.Current is not { } application) return;
        FollowWindows();

        string name = IsHighContrast ? "HighContrastTheme" : $"{theme}Theme";
        var merged = application.Resources.MergedDictionaries;
        ResourceDictionary? old = merged.FirstOrDefault(d => d.Source?.OriginalString.EndsWith("Theme.xaml", StringComparison.OrdinalIgnoreCase) == true);

        // Contrast themes are read again: the person may have changed from one to another
        if (old is null || IsHighContrast || old.Source.OriginalString != $"{Folder}{name}.xaml")
        {
            var next = new ResourceDictionary { Source = new Uri($"{Folder}{name}.xaml", UriKind.Absolute) };
            if (old is null) merged.Insert(0, next);
            else merged[merged.IndexOf(old)] = next;
        }

        foreach (Window window in application.Windows) ColorTitleBar(window);
        ThemeChanged?.Invoke(theme);
    }

    public static AppTheme Toggle()
    {
        Apply(CurrentTheme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark);
        return CurrentTheme;
    }

    /// <summary>Gives a window the font, the sharp text and the title bar of the program.</summary>
    public static void AttachTitleBarTheme(Window window)
    {
        window.SetResourceReference(Control.FontFamilyProperty, "BodyFont");
        window.UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(window, TextFormattingMode.Display);
        window.SourceInitialized += (_, _) => ColorTitleBar(window);
        ColorTitleBar(window);
    }

    private static void FollowWindows()
    {
        if (_followsWindows) return;
        _followsWindows = true;
        SystemParameters.StaticPropertyChanged += OnWindowsChanged;
    }

    private static void OnWindowsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SystemParameters.HighContrast)) return;

        // The new system colors arrive just after this message
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => Apply(CurrentTheme), System.Windows.Threading.DispatcherPriority.Background);
    }

    private static void ColorTitleBar(Window window)
    {
        try
        {
            nint handle = new WindowInteropHelper(window).Handle;
            if (handle == 0) return;

            // The cover is navy in both themes, so the text on it is always white. Contrast themes keep the title bar of Windows.
            int dark = IsHighContrast ? 0 : 1;
            if (DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int)) != 0)
            {
                _ = DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkModeLegacy, ref dark, sizeof(int));
            }

            // Windows 10 ignores this attribute
            int color = DwmwaDefaultColor;
            if (!IsHighContrast && window.TryFindResource("CoverBrush") is SolidColorBrush cover) color = cover.Color.R | (cover.Color.G << 8) | (cover.Color.B << 16);
            _ = DwmSetWindowAttribute(handle, DwmwaCaptionColor, ref color, sizeof(int));
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // Windows without these attributes keeps its own title bar
        }
    }

#pragma warning disable SYSLIB1054
    [DllImport("dwmapi.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int attrValue, int attrSize);
#pragma warning restore SYSLIB1054
}
