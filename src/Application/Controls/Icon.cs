using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace ITDeviceReporting.App.Controls;

/// <summary>
/// A line icon in the color of the text around it, drawn for this program on a 24 x 24 grid.
/// </summary>
public sealed class Icon : FrameworkElement
{
    private static readonly Dictionary<string, string> Lines = new(StringComparer.Ordinal)
    {
        ["page"] = "M6,3H15L19,7V21H6Z M14.5,3V7.5H19 M9.5,12H15.5 M9.5,16H13.5",
        ["docs"] = "M8,3H16L20,7V17H8Z M15.5,3V7.5H20 M8,7H4V21H16V17 M11.5,12.5H16.5",
        ["pulse"] = "M3,12H7L10,5L14,19L17,12H21",
        ["laptop"] = "M5,5H19V15H5Z M2.5,19H21.5 M10,15V15.1",
        ["desktop"] = "M3,4H21V16H3Z M9,20.5H15 M12,16V20.5",
        ["cpu"] = "M6,6H18V18H6Z M9.5,9.5H14.5V14.5H9.5Z M9,3V6 M15,3V6 M9,18V21 M15,18V21 M3,9H6 M3,15H6 M18,9H21 M18,15H21",
        ["chip"] = "M6,6H18V18H6Z M9,3V6 M15,3V6 M9,18V21 M15,18V21 M3,9H6 M3,15H6 M18,9H21 M18,15H21 M10,12L11.5,13.5L14.5,10.5",
        ["ram"] = "M3,7H21V16H3Z M7,10V13 M12,10V13 M17,10V13 M6,16V19 M10,16V19 M14,16V19 M18,16V19",
        ["disk"] = "M4,6A8,3 0 0 1 20,6A8,3 0 0 1 4,6 M4,6V18A8,3 0 0 0 20,18V6 M4,12A8,3 0 0 0 20,12",
        ["battery"] = "M3,8H18V16H3Z M21,11V13 M6.5,11V13 M10.5,11V13",
        ["windows"] = "M4,4H11V11H4Z M13,4H20V11H13Z M4,13H11V20H4Z M13,13H20V20H13Z",
        ["gpu"] = "M3,6H21V16H3Z M12,11m-2.6,0a2.6,2.6 0 1 0 5.2,0a2.6,2.6 0 1 0 -5.2,0 M6,16V19.5H12",
        ["shield"] = "M12,3L20,6V11.5C20,16.5 16.6,19.8 12,21.5C7.4,19.8 4,16.5 4,11.5V6Z M8.8,12L11.2,14.4L15.4,9.8",
        ["bug"] = "M8,9A4,4 0 0 1 16,9V15A4,4 0 0 1 8,15Z M4,8L8,10 M4,13H8 M4,18L8,16 M20,8L16,10 M20,13H16 M20,18L16,16 M9.5,5.5L8,3.5 M14.5,5.5L16,3.5",
        ["network"] = "M3,9.5A13,13 0 0 1 21,9.5 M6,13A9,9 0 0 1 18,13 M9,16.4A4.6,4.6 0 0 1 15,16.4 M12,20V20.1",
        ["apps"] = "M4,4H10V10H4Z M14,4H20V10H14Z M4,14H10V20H4Z M17,14V20 M14,17H20",
        ["mask"] = "M3,12C5.5,7.5 8.5,5.5 12,5.5C13.5,5.5 14.9,5.9 16.2,6.6 M18.6,8.4C19.5,9.4 20.3,10.6 21,12C18.5,16.5 15.5,18.5 12,18.5C10.4,18.5 8.9,18.1 7.5,17.3 M4,20L20,4",
        ["word"] = "M6,3H15L19,7V21H6Z M14.5,3V7.5H19 M9,12L10.3,17L12.5,13L14.7,17L16,12",
        ["share"] = "M12,3V15 M7.5,7L12,2.8L16.5,7 M6,11H4V21H20V11H18",
        ["copy"] = "M9,9H20V21H9Z M15,9V4H4V15H9",
        ["mail"] = "M3,5H21V19H3Z M3.5,6L12,13L20.5,6",
        ["open"] = "M13,4H20V11 M20,4L11,13 M17,14V20H4V7H10",
        ["folder"] = "M3,5H10L12,8H21V19H3Z",
        ["more"] = "M5.5,12V12.1 M12,12V12.1 M18.5,12V12.1",
        ["search"] = "M10.5,4a6.5,6.5 0 1 0 0,13a6.5,6.5 0 1 0 0,-13 M15.3,15.3L20.5,20.5",
        ["plus"] = "M12,5V19 M5,12H19",
        ["check"] = "M5,12.5L10,17.5L19.5,7",
        ["close"] = "M6,6L18,18 M18,6L6,18",
        ["right"] = "M9,5L16,12L9,19",
        ["left"] = "M15,5L8,12L15,19",
        ["down"] = "M5,9L12,16L19,9",
        ["settings"] = "M4,7H13 M17,7H20 M15,5V9 M4,17H7 M11,17H20 M9,15V19 M4,12H20",
        ["info"] = "M12,3a9,9 0 1 0 0,18a9,9 0 1 0 0,-18 M12,11V16.5 M12,7.6V7.7",
        ["moon"] = "M20,14.5A8.5,8.5 0 1 1 9.5,4A7,7 0 0 0 20,14.5Z",
        ["sun"] = "M12,7.5a4.5,4.5 0 1 0 0,9a4.5,4.5 0 1 0 0,-9 M12,2V4 M12,20V22 M2,12H4 M20,12H22 M4.9,4.9L6.3,6.3 M17.7,17.7L19.1,19.1 M4.9,19.1L6.3,17.7 M17.7,6.3L19.1,4.9",
        ["globe"] = "M12,3a9,9 0 1 0 0,18a9,9 0 1 0 0,-18 M3,12H21 M12,3C8,7.5 8,16.5 12,21 M12,3C16,7.5 16,16.5 12,21",
        ["trash"] = "M4,6H20 M9,6V3.5H15V6 M6,6L7,21H17L18,6 M10,10V17 M14,10V17",
        ["edit"] = "M4,20L5,15.5L16,4.5L19.5,8L8.5,19Z M13.5,7L17,10.5",
        ["compare"] = "M4,5H10V19H4Z M14,5H20V19H14Z M12,2.5V21.5",
        ["form"] = "M6,5H4V21H20V5H18 M8,3H16V7H8Z M8,12H16 M8,16H13",
        ["list"] = "M8,6H20 M8,12H20 M8,18H20 M4,6V6.1 M4,12V12.1 M4,18V18.1",
        ["grid"] = "M4,4H10V10H4Z M14,4H20V10H14Z M4,14H10V20H4Z M14,14H20V20H14Z",
        ["home"] = "M3.5,11.5L12,4L20.5,11.5 M6,9.5V20H18V9.5 M10,20V14H14V20",
        ["clock"] = "M12,3a9,9 0 1 0 0,18a9,9 0 1 0 0,-18 M12,7V12L15.5,14",
        ["warning"] = "M12,4L21.5,20H2.5Z M12,10V14.5 M12,17.2V17.3",
        ["user"] = "M12,4a4,4 0 1 0 0,8a4,4 0 1 0 0,-8 M4,21C4.6,17 7.6,15 12,15C16.4,15 19.4,17 20,21",
        ["download"] = "M12,3V15 M7.5,11L12,15.2L16.5,11 M4,20H20",
        ["refresh"] = "M19.5,10A8,8 0 1 0 20,13.5 M20,4.5V10H14.5",
        ["lock"] = "M5,11H19V21H5Z M8,11V8A4,4 0 0 1 16,8V11",
        ["stack"] = "M12,3L21,8L12,13L3,8Z M3.5,12.5L12,17.2L20.5,12.5 M3.5,16.8L12,21.5L20.5,16.8",
        ["play"] = "M7,4L19,12L7,20Z",
        ["spark"] = "M12,3L13.8,10.2L21,12L13.8,13.8L12,21L10.2,13.8L3,12L10.2,10.2Z",
    };

    private static readonly Dictionary<string, Geometry> Cache = new(StringComparer.Ordinal);

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(string), typeof(Icon), new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size), typeof(double), typeof(Icon), new FrameworkPropertyMetadata(20.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(double), typeof(Icon), new FrameworkPropertyMetadata(1.8, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(Icon), new FrameworkPropertyMetadata(SystemColors.ControlTextBrush, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public Icon()
    {
        IsHitTestVisible = false;
    }

    public static IEnumerable<string> Kinds => Lines.Keys;

    public string Kind
    {
        get => (string)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public double Size
    {
        get => (double)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    public double Stroke
    {
        get => (double)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    protected override Size ArrangeOverride(Size finalSize) => new(Size, Size);

    protected override void OnRender(DrawingContext drawingContext)
    {
        // A template sets the kind by binding, and that can come after the first drawing
        if (string.IsNullOrEmpty(Kind)) return;
        if (!Cache.TryGetValue(Kind, out Geometry? shape))
        {
            if (!Lines.TryGetValue(Kind, out string? data)) return;
            shape = Geometry.Parse(data);
            shape.Freeze();
            Cache[Kind] = shape;
        }

        double scale = Size / 24.0;

        // Small icons need a slightly heavier line to keep the same weight as the text beside them
        var pen = new Pen(Foreground, Stroke * (Kind == "more" ? 1.7 : Size < 18 ? 1.12 : 1))
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        drawingContext.PushTransform(new ScaleTransform(scale, scale));
        drawingContext.DrawGeometry(null, pen, shape);
        drawingContext.Pop();
    }
}
