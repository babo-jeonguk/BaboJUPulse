using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace BaboJUPulse.Tray;

internal static class PulsePromptVisuals
{
    internal static void ApplyTone(
        FrameworkElement resourceOwner,
        TextBlock toneText,
        Path toneIcon,
        PulsePromptTone tone)
    {
        ArgumentNullException.ThrowIfNull(resourceOwner);
        ArgumentNullException.ThrowIfNull(toneText);
        ArgumentNullException.ThrowIfNull(toneIcon);

        var (label, iconKey, strokeBrush, labelBrush) = tone switch
        {
            PulsePromptTone.Information =>
                ("Information", "Icon.Info", "Brush.Text.Accent", "Brush.Text.Accent"),
            PulsePromptTone.Caution =>
                ("Caution", "Icon.Warning", "Brush.Status.Caution.Fill", "Brush.Status.Caution.Foreground"),
            PulsePromptTone.Error =>
                ("Error", "Icon.Error", "Brush.Status.Critical.Fill", "Brush.Status.Critical.Foreground"),
            _ => throw new ArgumentOutOfRangeException(nameof(tone)),
        };
        toneText.Text = label;
        toneIcon.Data = (Geometry)resourceOwner.FindResource(iconKey);
        toneIcon.SetResourceReference(Shape.StrokeProperty, strokeBrush);
        toneText.SetResourceReference(TextBlock.ForegroundProperty, labelBrush);
    }

    internal static void ConfigureCloseButton(
        FrameworkElement resourceOwner,
        Button closeButton,
        string accessibleName)
    {
        ArgumentNullException.ThrowIfNull(resourceOwner);
        ArgumentNullException.ThrowIfNull(closeButton);
        ArgumentException.ThrowIfNullOrWhiteSpace(accessibleName);

        AutomationProperties.SetName(closeButton, accessibleName);
        AutomationProperties.SetHelpText(closeButton, accessibleName + ".");
        closeButton.ToolTip = new ToolTip
        {
            Style = (Style)resourceOwner.FindResource("SettingsToolTip"),
            Content = accessibleName + ".",
        };
    }
}
