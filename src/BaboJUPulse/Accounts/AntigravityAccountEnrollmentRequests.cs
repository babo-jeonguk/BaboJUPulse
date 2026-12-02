using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas.Antigravity;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Antigravity-specific UI composition. It maps the local dialog to the shared
/// enrollment request and renders the manual forwarding command after enrollment. The
/// intended email is transient request input and is never persisted. This type never
/// edits Antigravity settings or executes an existing status line.
/// </summary>
internal static class AntigravityAccountEnrollmentRequests
{
    internal static AccountEnrollmentRequest Create(
        string alias,
        string intendedEmail,
        bool consentGranted) =>
        new(
            alias,
            consentGranted,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [AntigravityProviderComposition.IntendedEmailKey] = intendedEmail,
            });

    internal static string CreateInstallationMessage(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var generation = ReadSetting(
            configuration,
            AntigravityProviderComposition.CaptureGenerationKey);
        var context = ReadSetting(
            configuration,
            AntigravityProviderComposition.CaptureContextKey);
        return string.Join(
            Environment.NewLine,
            "The Antigravity account is enrolled as an unverified local capture context.",
            string.Empty,
            "Forwarding command (replace <forwarder-path> with the helper you published):",
            $"\"<forwarder-path>\" --capture {generation} --context {context}",
            string.Empty,
            "Add it to your own Antigravity statusLine settings at %USERPROFILE%\\.gemini\\antigravity-cli\\settings.json. Set stack_with_default to true if you want to keep the built-in status line. If you already use a status line, wrap both commands so the same stdin reaches each and your existing stdout is preserved. BaboJUPulse does not edit or restore Antigravity settings.",
            string.Empty,
            "Before switching account emails, stop old sessions, remove this account, and enroll again with the intended email. Never reuse the old capture generation.");
    }

    private static string ReadSetting(AccountConfiguration configuration, string key) =>
        configuration.ProviderSettings.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : "<missing>";
}
