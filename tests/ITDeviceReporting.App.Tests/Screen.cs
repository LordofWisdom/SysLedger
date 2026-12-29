using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace ITDeviceReporting.App.Tests;

/// <summary>Looks at a window like a person would: is text cut off, is a button without a name, does something leave the window?</summary>
internal static partial class Screen
{
    public static List<string> Problems(Visual root, double width)
    {
        var problems = new List<string>();
        foreach (FrameworkElement element in Visible(root).OfType<FrameworkElement>())
        {
            switch (element)
            {
                case TextBlock { Text.Length: > 0 } text:
                    if (text.FontSize < 12) problems.Add($"small text ({text.FontSize}): {text.Text}");
                    if (KeyOnly().IsMatch(text.Text)) problems.Add($"text without a translation: {text.Text}");
                    if (text.TextTrimming == TextTrimming.None && LayoutInformation.GetLayoutClip(text) is { } clip && IsCut(text, clip)) problems.Add($"cut text: {text.Text}");
                    if (Leaves(text, root, width)) problems.Add($"text leaves the window: {text.Text}");
                    break;
                case ButtonBase or TextBoxBase or Selector when element.TemplatedParent is null or ContentPresenter && element is not GridViewColumnHeader { Role: GridViewColumnHeaderRole.Padding }:
                    if (Name(element).Length == 0) problems.Add($"without a name: {element.GetType().Name} in {Path(element)}");
                    if (element is ButtonBase && Leaves(element, root, width)) problems.Add($"button leaves the window: {Name(element)}");
                    break;
            }
        }

        return problems.Distinct().ToList();
    }

    public static IEnumerable<DependencyObject> Visible(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            // A picture of a sheet of paper has its own sizes
            if (child is UIElement { IsVisible: false } or Viewbox) continue;
            yield return child;
            foreach (DependencyObject below in Visible(child)) yield return below;
        }
    }

    /// <summary>What a screen reader says: the own name, or the text of the label in front of it.</summary>
    public static string Name(UIElement element) => UIElementAutomationPeer.CreatePeerForElement(element)?.GetName() is { Length: > 0 } name ? name
        : AutomationProperties.GetLabeledBy(element) is { } label ? UIElementAutomationPeer.CreatePeerForElement(label)?.GetName() ?? string.Empty
        : string.Empty;

    // Rounding to whole pixels takes a part of a pixel from many elements; nobody sees that
    private static bool IsCut(TextBlock text, Geometry clip) =>
        clip.Bounds.Width < text.ActualWidth - 1.5 || clip.Bounds.Height < text.ActualHeight - 1.5;

    private static bool Leaves(FrameworkElement element, Visual root, double width)
    {
        if (element.ActualWidth < 1) return false;
        Rect place = element.TransformToAncestor(root).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
        return place.Left < -1 || place.Right > width + 1;
    }

    private static string Path(DependencyObject element)
    {
        var parts = new List<string>();
        for (DependencyObject? at = element; at is not null && parts.Count < 6; at = VisualTreeHelper.GetParent(at))
        {
            if (at is FrameworkElement { Name.Length: > 0 } named) parts.Add($"{at.GetType().Name}#{named.Name}");
            else if (at is Control or ContentPresenter) parts.Add(at.GetType().Name);
        }

        return string.Join(" < ", parts);
    }

    [GeneratedRegex(@"^[a-z]+(\.[a-zA-Z0-9]+)+$")]
    private static partial Regex KeyOnly();
}
