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
/// The confirm handlers run the authoritative checks. While the user edits, only empty required fields
/// and the consent are checked.
/// </summary>
internal static class EnrollmentDialogInput
{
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
