using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using BaboJUPulse.Core.Accounts;

namespace BaboJUPulse.Tray;

internal interface IEnrollmentFeedback
{
    void ShowError(string message, UIElement focusTarget);

    void ClearError();
}

/// <summary>
/// Provider-specific input validation and the OpenCode Go PasswordBox copy/readiness
/// helpers. The confirm handlers still call these authoritative checks; per-keystroke
/// footer readiness only observes non-empty required fields and consent.
/// </summary>
internal static class EnrollmentDialogInput
{
    internal static bool ValidateCodex(
        string alias,
        string executablePath,
        string? codexHome,
        bool consent,
        TextBox aliasBox,
        TextBox executableBox,
        TextBox homeBox,
        CheckBox consentBox,
        IEnrollmentFeedback controller)
    {
        if (string.IsNullOrWhiteSpace(alias))
        {
            controller.ShowError("Enter an account alias.", aliasBox);
            return false;
        }

        if (alias.Length > 80)
        {
            controller.ShowError("The account alias is too long.", aliasBox);
            return false;
        }

        if (string.IsNullOrWhiteSpace(executablePath) ||
            !Path.IsPathFullyQualified(executablePath) ||
            !File.Exists(executablePath))
        {
            controller.ShowError(
                "Select an existing absolute path to the Windows-native Codex executable.",
                executableBox);
            return false;
        }

        if (!string.Equals(Path.GetExtension(executablePath), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            controller.ShowError("Select a Windows-native .exe Codex executable.", executableBox);
            return false;
        }

        if (codexHome is { } home && (!Path.IsPathFullyQualified(home) || !Directory.Exists(home)))
        {
            controller.ShowError(
                "The Codex home must be an existing absolute directory, or blank.",
                homeBox);
            return false;
        }

        if (!consent)
        {
            controller.ShowError(
                "Consent is required before BaboJUPulse can start the Codex app server.",
                consentBox);
            return false;
        }

        return true;
    }

    internal static bool ValidateClaudeCode(
        string alias,
        string configDirectory,
        bool consent,
        TextBox aliasBox,
        TextBox directoryBox,
        CheckBox consentBox,
        IEnrollmentFeedback controller)
    {
        if (string.IsNullOrWhiteSpace(alias))
        {
            controller.ShowError("Enter an account alias.", aliasBox);
            return false;
        }

        if (alias.Length > 80)
        {
            controller.ShowError("The account alias is too long.", aliasBox);
            return false;
        }

        if (string.IsNullOrWhiteSpace(configDirectory) ||
            !Path.IsPathFullyQualified(configDirectory) ||
            !Directory.Exists(configDirectory))
        {
            controller.ShowError(
                "Select an existing absolute Claude Code configuration directory for this account.",
                directoryBox);
            return false;
        }

        if (!consent)
        {
            controller.ShowError(
                "Consent is required before BaboJUPulse can create the local capture enrollment.",
                consentBox);
            return false;
        }

        return true;
    }

    internal static bool ValidateOpenCodeGo(
        string alias,
        string password,
        bool consent,
        TextBox aliasBox,
        PasswordBox keyBox,
        CheckBox consentBox,
        IEnrollmentFeedback controller)
    {
        if (string.IsNullOrWhiteSpace(alias))
        {
            controller.ShowError("Enter an account alias.", aliasBox);
            return false;
        }

        if (alias.Length > 80)
        {
            controller.ShowError("The account alias is too long.", aliasBox);
            return false;
        }

        if (string.IsNullOrEmpty(password))
        {
            controller.ShowError("Enter the OpenCode Go API key.", keyBox);
            return false;
        }

        if (Encoding.UTF8.GetByteCount(password) > ProviderSecret.MaximumSecretBytes)
        {
            controller.ShowError("The API key is too long.", keyBox);
            return false;
        }

        if (password.Any(char.IsControl) || password.Any(char.IsWhiteSpace))
        {
            controller.ShowError(
                "The API key contains whitespace or control characters. Paste only the key value.",
                keyBox);
            return false;
        }

        if (!consent)
        {
            controller.ShowError(
                "Consent is required before BaboJUPulse can store and use the key.",
                consentBox);
            return false;
        }

        return true;
    }

    internal static bool ValidateAntigravity(
        string alias,
        string executablePath,
        bool consent,
        TextBox aliasBox,
        TextBox executableBox,
        CheckBox consentBox,
        IEnrollmentFeedback controller)
    {
        if (string.IsNullOrWhiteSpace(alias))
        {
            controller.ShowError("Enter an account alias.", aliasBox);
            return false;
        }

        if (alias.Length > 80)
        {
            controller.ShowError("The account alias is too long.", aliasBox);
            return false;
        }

        if (string.IsNullOrWhiteSpace(executablePath) ||
            !Path.IsPathRooted(executablePath))
        {
            controller.ShowError(
                "Select the existing Antigravity CLI executable.",
                executableBox);
            return false;
        }

        if (!consent)
        {
            controller.ShowError(
                "Consent is required before BaboJUPulse can enroll the manual CLI source.",
                consentBox);
            return false;
        }

        return true;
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
