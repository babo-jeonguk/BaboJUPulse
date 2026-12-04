using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Claude Code-specific UI composition. It maps the local dialog to the shared
/// enrollment request and renders the manual forwarding command after enrollment. The
/// selected configuration directory is a non-secret local context declaration; it is
/// never read. This type never edits Claude settings or executes an existing status line.
/// </summary>
internal static class ClaudeCodeAccountEnrollmentRequests
{
    internal static AccountEnrollmentRequest Create(
        string alias,
        string configDirectory,
        bool consentGranted) =>
        new(
            alias,
            consentGranted,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [ClaudeCodeProviderComposition.ConfigDirectoryKey] = configDirectory,
            });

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
            "Install this forwarding command in the Claude Code user statusLine setting for the configuration directory you selected (CLAUDE_CONFIG_DIR). Each account needs its own existing context directory and its own command.",
            string.Empty,
            "Forwarding command (replace <forwarder-path> with the helper you published):",
            $"\"<forwarder-path>\" --capture {generation} --context {context}",
            string.Empty,
            "Add it to your own Claude Code settings, or wrap it with an existing status line so the same stdin reaches both commands and your existing stdout is preserved. BaboJUPulse does not edit or restore Claude settings. A project-local, shared-project, or managed statusLine setting can replace or suppress the command.",
            string.Empty,
            "Distinct configuration directories are local contexts, not proof of distinct subscriptions. Shared environment credentials, a keyless Console login stored outside the directory, or copying this command into another context can defeat the intended routing; BaboJUPulse cannot verify which directory produced a snapshot.",
            string.Empty,
            "Before switching accounts, organizations, or configuration contexts, stop old sessions, remove this account, and enroll again. Never reuse the old capture generation.");
    }

    private static string ReadSetting(AccountConfiguration configuration, string key) =>
        configuration.ProviderSettings.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : "<missing>";
}
