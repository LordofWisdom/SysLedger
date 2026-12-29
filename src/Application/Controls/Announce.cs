using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;

namespace ITDeviceReporting.App.Controls;

/// <summary>Tells a screen reader that a text appeared or changed. WPF does not do it for a live region by itself.</summary>
public static class Announce
{
    /// <summary>Bound to what changes; an empty value is not announced.</summary>
    public static readonly DependencyProperty OnProperty = DependencyProperty.RegisterAttached(
        "On", typeof(object), typeof(Announce), new PropertyMetadata(null, OnChanged));

    public static object? GetOn(DependencyObject element) => element.GetValue(OnProperty);

    public static void SetOn(DependencyObject element, object? value) => element.SetValue(OnProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element) return;
        if (AutomationProperties.GetLiveSetting(element) == AutomationLiveSetting.Off) AutomationProperties.SetLiveSetting(element, AutomationLiveSetting.Polite);
        if (e.NewValue is null or "" or false || !AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged)) return;

        // After the text itself has been updated
        element.Dispatcher.BeginInvoke(
            () => (UIElementAutomationPeer.FromElement(element) ?? UIElementAutomationPeer.CreatePeerForElement(element))?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged),
            System.Windows.Threading.DispatcherPriority.ContextIdle);
    }
}
