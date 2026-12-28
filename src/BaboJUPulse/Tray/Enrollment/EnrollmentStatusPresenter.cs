using System.Windows.Controls;
using System.Windows.Shapes;
using BaboJUPulse.Core.Presentation.Enrollment;

namespace BaboJUPulse.Tray.Enrollment;

internal static class EnrollmentStatusPresenter
{
    internal static EnrollmentReadiness ApplyReadiness(
        TextBlock statusText,
        Shape statusDot,
        Button confirmButton,
        bool hasError,
        bool hasRequiredFields,
        bool hasConsent,
        bool isRebind,
        bool canSubmit = true)
    {
        ArgumentNullException.ThrowIfNull(statusText);
        ArgumentNullException.ThrowIfNull(statusDot);
        ArgumentNullException.ThrowIfNull(confirmButton);

        var readiness = EnrollmentReadinessEvaluator.Evaluate(
            hasError,
            hasRequiredFields,
            hasConsent,
            isRebind);
        ApplyStatus(statusText, statusDot, readiness.Caption, readiness.Tone);
        confirmButton.IsEnabled = readiness.CanConfirm && canSubmit;
        return readiness;
    }

    internal static void ApplyStatus(
        TextBlock statusText,
        Shape statusDot,
        string caption,
        EnrollmentStatusTone tone)
    {
        ArgumentNullException.ThrowIfNull(statusText);
        ArgumentNullException.ThrowIfNull(statusDot);
        ArgumentException.ThrowIfNullOrWhiteSpace(caption);
        statusText.Text = caption;
        System.Windows.Automation.AutomationProperties.SetName(statusText, caption);
        statusDot.SetResourceReference(
            Shape.FillProperty,
            tone switch
            {
                EnrollmentStatusTone.Error => "Brush.Status.Critical.Fill",
                EnrollmentStatusTone.Pending => "Brush.Text.Accent",
                _ => "Brush.Status.Healthy.Fill",
            });
    }
}
