using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ITDeviceReporting.App.Controls;

/// <summary>Short movements that show what appeared. They follow the Windows setting that turns animations off.</summary>
public static class Motion
{
    /// <summary>"Rise": the element comes up a little when it becomes visible.</summary>
    public static readonly DependencyProperty EnterProperty = DependencyProperty.RegisterAttached(
        "Enter", typeof(string), typeof(Motion), new PropertyMetadata(null, OnEnterChanged));

    /// <summary>Tests take pictures and must not wait for a movement.</summary>
    internal static bool IsStill { get; set; }

    public static bool IsOn => !IsStill && SystemParameters.ClientAreaAnimation;

    public static string? GetEnter(DependencyObject element) => (string?)element.GetValue(EnterProperty);

    public static void SetEnter(DependencyObject element, string? value) => element.SetValue(EnterProperty, value);

    private static void OnEnterChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element) return;
        element.IsVisibleChanged -= OnVisibleChanged;
        if (e.NewValue is not null) element.IsVisibleChanged += OnVisibleChanged;
    }

    private static void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IsOn || e.NewValue is not true) return;
        var element = (FrameworkElement)sender;
        var time = TimeSpan.FromMilliseconds(220);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, time) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        var shift = new TranslateTransform();
        element.RenderTransform = shift;
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, time) { EasingFunction = ease });
    }
}
