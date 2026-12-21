using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

/// <summary>
/// Shared shell presentation mutations (header, details, footer readiness, status, and
/// action visibility) used by the Add account and standalone enrollment windows.
/// </summary>
internal static class EnrollmentShellPresenter
{
    internal static void SetHeader(
        EnrollmentShell shell,
        string title,
        string accessibleTitle,
        string closeAccessibleName,
        string iconResourceKey)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(accessibleTitle);
        ArgumentException.ThrowIfNullOrWhiteSpace(closeAccessibleName);
        ArgumentException.ThrowIfNullOrWhiteSpace(iconResourceKey);
        shell.HeadingText.Text = title;
        AutomationProperties.SetName(shell.HeadingText, accessibleTitle);
        AutomationProperties.SetName(shell.CloseButton, closeAccessibleName);
        if (shell.TryFindResource(iconResourceKey) is Geometry geometry)
        {
            shell.HeaderIconPath.Data = geometry;
        }
    }

    internal static void SetDetails(
        EnrollmentShell shell,
        ProviderEnrollmentPresentation? presentation)
    {
        ArgumentNullException.ThrowIfNull(shell);
        if (presentation is null)
        {
            shell.DetailsExpander.DataContext = null;
            shell.DetailsExpander.Visibility = Visibility.Collapsed;
            return;
        }

        shell.DetailsExpander.DataContext = presentation;
        shell.DetailsExpander.Visibility = Visibility.Visible;
    }

    internal static void ResetDetails(EnrollmentShell shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        shell.Chrome?.ResetDetailsForProviderChange();
    }

    internal static void ConfigurePrimary(
        EnrollmentShell shell,
        string content,
        string accessibleName)
    {
        ArgumentNullException.ThrowIfNull(shell);
        shell.ConfirmButton.Content = content;
        AutomationProperties.SetName(shell.ConfirmButton, accessibleName);
        shell.ConfirmToolTip.Content = accessibleName;
    }

    internal static void SetStatus(
        EnrollmentShell shell,
        string caption,
        EnrollmentStatusTone tone)
    {
        ArgumentNullException.ThrowIfNull(shell);
        EnrollmentStatusPresenter.ApplyStatus(
            shell.EnrollmentStatusText,
            shell.EnrollmentStatusDot,
            caption,
            tone);
    }

    internal static void ApplyReadiness(
        EnrollmentShell shell,
        bool hasError,
        bool hasRequiredFields,
        bool hasConsent,
        bool isRebind,
        bool canSubmit)
    {
        ArgumentNullException.ThrowIfNull(shell);
        var readiness = EnrollmentReadinessEvaluator.Evaluate(
            hasError,
            hasRequiredFields,
            hasConsent,
            isRebind);
        SetStatus(shell, readiness.Caption, readiness.Tone);
        shell.ConfirmButton.IsEnabled = readiness.CanConfirm && canSubmit;
    }

    internal static void SetActions(
        EnrollmentShell shell,
        bool cancelVisible,
        bool confirmVisible,
        bool doneVisible)
    {
        ArgumentNullException.ThrowIfNull(shell);
        shell.CancelButton.Visibility = cancelVisible ? Visibility.Visible : Visibility.Collapsed;
        shell.ConfirmButton.Visibility = confirmVisible ? Visibility.Visible : Visibility.Collapsed;
        shell.DoneButton.Visibility = doneVisible ? Visibility.Visible : Visibility.Collapsed;
    }

    internal static void SetCancelEnabled(EnrollmentShell shell, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(shell);
        shell.CancelButton.IsEnabled = enabled;
    }

    internal static void SetConfirmEnabled(EnrollmentShell shell, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(shell);
        shell.ConfirmButton.IsEnabled = enabled;
    }

    internal static void SetDoneEnabled(EnrollmentShell shell, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(shell);
        shell.DoneButton.IsEnabled = enabled;
    }
}
