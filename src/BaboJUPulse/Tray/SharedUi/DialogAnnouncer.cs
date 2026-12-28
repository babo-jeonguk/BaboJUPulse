using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace BaboJUPulse.Tray.SharedUi;

internal static class DialogAnnouncer
{
    internal static void Announce(TextBlock liveRegion, string? message)
    {
        ArgumentNullException.ThrowIfNull(liveRegion);
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        liveRegion.Text = message;
        AutomationProperties.SetName(liveRegion, message);
        var peer = UIElementAutomationPeer.FromElement(liveRegion) ??
            UIElementAutomationPeer.CreatePeerForElement(liveRegion);
        peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
