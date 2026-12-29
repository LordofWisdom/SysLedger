using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace ITDeviceReporting.App.Controls;

/// <summary>A button that opens its menu with a click. The menu reaches the commands through the Tag of the button, because it is not part of the window.</summary>
public sealed class MenuButton : Button
{
    protected override void OnClick()
    {
        base.OnClick();
        if (ContextMenu is not { } menu) return;
        menu.DataContext = DataContext;
        menu.PlacementTarget = this;
        menu.Placement = PlacementMode.Bottom;
        menu.VerticalOffset = 4;
        menu.IsOpen = true;
    }
}
