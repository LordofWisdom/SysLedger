using System.Windows.Automation;
using System.Windows.Controls;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.App;

/// <summary>Shows which part of a segmented control is active: raised surface, outline, darker text and a state for screen readers.</summary>
internal static class SegmentedControl
{
    public static void Mark(Button part, bool active, ILocalizer? localizer)
    {
        if (active)
        {
            part.SetResourceReference(Control.BackgroundProperty, "HeaderTabActiveBrush");
            part.SetResourceReference(Control.BorderBrushProperty, "BorderBrushStrong");
            part.SetResourceReference(Control.ForegroundProperty, "HeaderTabActiveFgBrush");
        }
        else
        {
            part.ClearValue(Control.BackgroundProperty);
            part.ClearValue(Control.BorderBrushProperty);
            part.ClearValue(Control.ForegroundProperty);
        }
        AutomationProperties.SetItemStatus(part, active && localizer is not null ? localizer.Get("nav.selected") : string.Empty);
    }
}
