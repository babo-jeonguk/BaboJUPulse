using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace BaboJUPulse.Tray.Enrollment;

internal interface IEnrollmentFeedback
{
    void ShowError(string message, UIElement focusTarget);

    void ClearError();
}

/// <summary>
/// Shows the provider's input check in the form, and holds the OpenCode Go PasswordBox
/// copy/readiness helpers. The confirm handlers still run the authoritative checks;
/// per-keystroke footer readiness only observes non-empty required fields and consent.
/// </summary>
internal static class EnrollmentDialogInput
{
    /// <summary>Shows a rejected value at its own control.</summary>
    internal static bool Validate(IEnrollmentEditor editor, IEnrollmentFeedback feedback)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(feedback);
        if (editor.Input.Check(editor.HasConsent) is not { } error)
        {
            return true;
        }

        feedback.ShowError(error.Message, editor.ControlOf(error.Field));
        return false;
    }

    internal static bool TryCopyOpenCodeKey(PasswordBox keyBox, out byte[] key)
    {
        var password = keyBox.Password;
        if (string.IsNullOrEmpty(password))
        {
            key = [];
            return false;
        }

        key = Encoding.UTF8.GetBytes(password);
        keyBox.Password = string.Empty;
        return true;
    }

    internal static bool HasOpenCodeKey(PasswordBox keyBox)
    {
        using var secret = keyBox.SecurePassword;
        return secret.Length > 0;
    }
}
