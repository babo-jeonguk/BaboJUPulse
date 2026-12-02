using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Claude Code-specific UI composition. It maps the local dialog to the shared
/// enrollment request and renders the manual forwarding command after enrollment.
/// It never edits Claude settings or executes the user's existing status line.
/// </summary>
internal static class ClaudeCodeAccountEnrollmentRequests
{
    internal static AccountEnrollmentRequest Create(string alias, bool consentGranted) =>
        new(
            alias,
            consentGranted,
            new Dictionary<string, string>(StringComparer.Ordinal));

    internal static string CreateInstallationMessage(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var generation = ReadSetting(
            configuration,
            ClaudeCodeProviderComposition.CaptureGenerationKey);
        var context = ReadSetting(
            configuration,
            ClaudeCodeProviderComposition.CaptureContextKey);
        return string.Join(
            Environment.NewLine,
            "The Claude Code account is enrolled as an unverified local capture context.",
            string.Empty,
            "Forwarding command (replace <forwarder-path> with the helper you published):",
            $"\"<forwarder-path>\" --capture {generation} --context {context}",
            string.Empty,
            "Add it to your own Claude Code statusLine settings, or wrap it with your existing status line so the same stdin reaches both commands and your existing stdout is preserved. BaboJUPulse does not edit or restore Claude settings.",
            string.Empty,
            "Before switching accounts, organizations, or configuration contexts, stop old sessions, remove this account, and enroll again. Never reuse the old capture generation.");
    }

    private static string ReadSetting(AccountConfiguration configuration, string key) =>
        configuration.ProviderSettings.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : "<missing>";
}
