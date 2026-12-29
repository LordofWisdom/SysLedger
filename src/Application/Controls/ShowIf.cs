using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace ITDeviceReporting.App.Controls;

/// <summary>
/// Shows an element for certain values. The parameter lists them, separated by "|"; "!" in front turns it around.
/// Without values: true, a text, a number above zero or a filled list.
/// </summary>
public sealed class ShowIf : IValueConverter
{
    public static ShowIf Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool result = Matches(value, parameter as string);
        return targetType == typeof(Visibility) ? result ? Visibility.Visible : Visibility.Collapsed : result;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;

    internal static bool Matches(object? value, string? parameter)
    {
        bool inverted = parameter?.StartsWith('!') == true;
        string wanted = inverted ? parameter![1..] : parameter ?? string.Empty;
        bool result = wanted.Length > 0
            ? wanted.Split('|').Contains(System.Convert.ToString(value, CultureInfo.InvariantCulture), StringComparer.Ordinal)
            : value switch
            {
                null => false,
                bool flag => flag,
                string text => text.Length > 0,
                int number => number > 0,
                ICollection list => list.Count > 0,
                _ => true,
            };
        return result != inverted;
    }
}
