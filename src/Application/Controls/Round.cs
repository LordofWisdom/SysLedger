using System.Windows;
using System.Windows.Controls;

namespace ITDeviceReporting.App.Controls;

/// <summary>
/// A border for buttons whose corners never need more than half of its height. WPF would squeeze larger corners into
/// an ellipse, so the same style can be a clean pill in a large and in a small button.
/// </summary>
public sealed class Round : Border
{
    public static readonly DependencyProperty CornerProperty = DependencyProperty.Register(
        nameof(Corner), typeof(CornerRadius), typeof(Round), new FrameworkPropertyMetadata(default(CornerRadius), FrameworkPropertyMetadataOptions.AffectsArrange));

    public CornerRadius Corner
    {
        get => (CornerRadius)GetValue(CornerProperty);
        set => SetValue(CornerProperty, value);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double most = Math.Min(finalSize.Width, finalSize.Height) / 2;
        var fits = new CornerRadius(Math.Min(Corner.TopLeft, most), Math.Min(Corner.TopRight, most), Math.Min(Corner.BottomRight, most), Math.Min(Corner.BottomLeft, most));
        if (CornerRadius != fits) CornerRadius = fits;
        return base.ArrangeOverride(finalSize);
    }
}
