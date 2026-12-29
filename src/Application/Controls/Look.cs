using System.Windows;
using System.Windows.Media;

namespace ITDeviceReporting.App.Controls;

/// <summary>What the shared templates take from the style of a control: corners, the colors under the mouse, a hint in a field.</summary>
public static class Look
{
    public static readonly DependencyProperty CornerProperty = DependencyProperty.RegisterAttached("Corner", typeof(CornerRadius), typeof(Look), new FrameworkPropertyMetadata(default(CornerRadius)));
    public static readonly DependencyProperty HoverProperty = DependencyProperty.RegisterAttached("Hover", typeof(Brush), typeof(Look), new FrameworkPropertyMetadata(null));
    public static readonly DependencyProperty PressedProperty = DependencyProperty.RegisterAttached("Pressed", typeof(Brush), typeof(Look), new FrameworkPropertyMetadata(null));
    public static readonly DependencyProperty HintProperty = DependencyProperty.RegisterAttached("Hint", typeof(string), typeof(Look), new FrameworkPropertyMetadata(string.Empty));

    public static CornerRadius GetCorner(DependencyObject element) => (CornerRadius)element.GetValue(CornerProperty);

    public static void SetCorner(DependencyObject element, CornerRadius value) => element.SetValue(CornerProperty, value);

    public static Brush? GetHover(DependencyObject element) => (Brush?)element.GetValue(HoverProperty);

    public static void SetHover(DependencyObject element, Brush? value) => element.SetValue(HoverProperty, value);

    public static Brush? GetPressed(DependencyObject element) => (Brush?)element.GetValue(PressedProperty);

    public static void SetPressed(DependencyObject element, Brush? value) => element.SetValue(PressedProperty, value);

    public static string GetHint(DependencyObject element) => (string)element.GetValue(HintProperty);

    public static void SetHint(DependencyObject element, string value) => element.SetValue(HintProperty, value);
}
