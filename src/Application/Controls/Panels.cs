using System.Windows;
using System.Windows.Controls;

namespace ITDeviceReporting.App.Controls;

/// <summary>Cards of the same width in as many columns as fit; cards in a row have the same height.</summary>
public sealed class FlowGrid : Panel
{
    public static readonly DependencyProperty MinItemWidthProperty = DependencyProperty.Register(
        nameof(MinItemWidth), typeof(double), typeof(FlowGrid), new FrameworkPropertyMetadata(240.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(
        nameof(Gap), typeof(double), typeof(FlowGrid), new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty MaxColumnsProperty = DependencyProperty.Register(
        nameof(MaxColumns), typeof(int), typeof(FlowGrid), new FrameworkPropertyMetadata(12, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double MinItemWidth
    {
        get => (double)GetValue(MinItemWidthProperty);
        set => SetValue(MinItemWidthProperty, value);
    }

    public double Gap
    {
        get => (double)GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    public int MaxColumns
    {
        get => (int)GetValue(MaxColumnsProperty);
        set => SetValue(MaxColumnsProperty, value);
    }

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(bool), typeof(FlowGrid), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>The last row uses the whole width and the height that is left, so that no cell stays empty.</summary>
    public bool Fill
    {
        get => (bool)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    private double WidthOf(double all, int inRow, int columns)
    {
        int count = Fill ? inRow : columns;
        return Math.Max(0, (all - (Gap * (count - 1))) / count);
    }

    private List<UIElement> Shown => InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList();

    private int Columns(double width) => double.IsInfinity(width)
        ? Math.Clamp(Shown.Count, 1, MaxColumns)
        : Math.Clamp((int)((width + Gap) / (MinItemWidth + Gap)), 1, MaxColumns);

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement hidden in InternalChildren) if (hidden.Visibility == Visibility.Collapsed) hidden.Measure(default);
        int columns = Columns(availableSize.Width);
        double width = double.IsInfinity(availableSize.Width) ? MinItemWidth : Math.Max(0, (availableSize.Width - (Gap * (columns - 1))) / columns);
        double height = 0;
        foreach (UIElement[] row in Shown.Chunk(columns))
        {
            double wide = double.IsInfinity(availableSize.Width) ? width : WidthOf(availableSize.Width, row.Length, columns);
            foreach (UIElement child in row) child.Measure(new Size(wide, double.PositiveInfinity));
            height += (height > 0 ? Gap : 0) + row.Max(c => c.DesiredSize.Height);
        }

        return new Size((width * columns) + (Gap * (columns - 1)), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        int columns = Columns(finalSize.Width);
        double top = 0;
        UIElement[][] rows = Shown.Chunk(columns).ToArray();
        foreach (UIElement[] row in rows)
        {
            double width = WidthOf(finalSize.Width, row.Length, columns);
            double height = row.Max(c => c.DesiredSize.Height);
            if (Fill && row == rows[^1]) height = Math.Max(height, finalSize.Height - top);
            for (int i = 0; i < row.Length; i++) row[i].Arrange(new Rect(i * (width + Gap), top, width, height));
            top += height + Gap;
        }

        return finalSize;
    }
}

/// <summary>A main part and a part of fixed width beside it. Without room for both, the second one goes below.</summary>
public sealed class Beside : Panel
{
    public static readonly DependencyProperty SideWidthProperty = DependencyProperty.Register(
        nameof(SideWidth), typeof(double), typeof(Beside), new FrameworkPropertyMetadata(320.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(
        nameof(Gap), typeof(double), typeof(Beside), new FrameworkPropertyMetadata(20.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty StackBelowProperty = DependencyProperty.Register(
        nameof(StackBelow), typeof(double), typeof(Beside), new FrameworkPropertyMetadata(760.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double SideWidth
    {
        get => (double)GetValue(SideWidthProperty);
        set => SetValue(SideWidthProperty, value);
    }

    public double Gap
    {
        get => (double)GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    public double StackBelow
    {
        get => (double)GetValue(StackBelowProperty);
        set => SetValue(StackBelowProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (InternalChildren.Count == 0) return default;
        UIElement main = InternalChildren[0];
        UIElement? side = InternalChildren.Count > 1 ? InternalChildren[1] : null;
        if (side is null || side.Visibility == Visibility.Collapsed)
        {
            side?.Measure(default);
            main.Measure(availableSize);
            return main.DesiredSize;
        }

        if (availableSize.Width < StackBelow)
        {
            main.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            side.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            return new Size(Math.Max(main.DesiredSize.Width, side.DesiredSize.Width), main.DesiredSize.Height + Gap + side.DesiredSize.Height);
        }

        side.Measure(new Size(SideWidth, availableSize.Height));
        main.Measure(new Size(double.IsInfinity(availableSize.Width) ? double.PositiveInfinity : availableSize.Width - SideWidth - Gap, availableSize.Height));
        return new Size(main.DesiredSize.Width + Gap + SideWidth, Math.Max(main.DesiredSize.Height, side.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (InternalChildren.Count == 0) return finalSize;
        UIElement main = InternalChildren[0];
        UIElement? side = InternalChildren.Count > 1 ? InternalChildren[1] : null;
        if (side is null || side.Visibility == Visibility.Collapsed) main.Arrange(new Rect(finalSize));
        else if (finalSize.Width < StackBelow)
        {
            main.Arrange(new Rect(0, 0, finalSize.Width, main.DesiredSize.Height));
            side.Arrange(new Rect(0, main.DesiredSize.Height + Gap, finalSize.Width, Math.Max(side.DesiredSize.Height, finalSize.Height - main.DesiredSize.Height - Gap)));
        }
        else
        {
            main.Arrange(new Rect(0, 0, finalSize.Width - SideWidth - Gap, finalSize.Height));
            side.Arrange(new Rect(finalSize.Width - SideWidth, 0, SideWidth, finalSize.Height));
        }

        return finalSize;
    }
}
