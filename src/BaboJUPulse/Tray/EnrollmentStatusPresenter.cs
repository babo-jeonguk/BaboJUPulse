using System.Windows.Controls;
using System.Windows.Shapes;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

internal static class EnrollmentStatusPresenter
{
    internal static EnrollmentReadiness ApplyReadiness(
        TextBlock statusText,
        Shape statusDot,
        Button confirmButton,
        bool hasError,
        bool hasRequiredFields,
        bool hasConsent,
        bool isRebind)
    {
        ArgumentNullException.ThrowIfNull(statusText);
        ArgumentNullException.ThrowIfNull(statusDot);
        ArgumentNullException.ThrowIfNull(confirmButton);

        var readiness = EnrollmentReadinessEvaluator.Evaluate(
            hasError,
            hasRequiredFields,
            hasConsent,
            isRebind);
        statusText.Text = readiness.Caption;
        statusDot.SetResourceReference(
            Shape.FillProperty,
            readiness.Tone switch
            {
                EnrollmentStatusTone.Error => "Brush.Status.Critical.Fill",
                EnrollmentStatusTone.Pending => "Brush.Text.Accent",
                _ => "Brush.Status.Healthy.Fill",
            });
        confirmButton.IsEnabled = readiness.CanConfirm;
        return readiness;
    }
}
