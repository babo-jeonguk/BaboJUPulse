using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Claude Code-specific UI composition. It maps enrollment input to the shared request
/// and exposes a structured setup presentation for the exact committed account record.
/// The selected configuration directory is a non-secret local context declaration;
/// enrollment and refresh do not read it, and the setup view checks only `statusLine` in
/// its `settings.json` while setup is open. This type never edits Claude settings or
/// executes an existing status line.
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

    internal static ClaudeCodeSetupPresentation CreateSetupPresentation(
        QuotaAccountId? committedAccountId,
        AccountConfiguration? configuration) =>
        ClaudeCodeSetupPresentation.Create(
            configuration,
            committedAccountId,
            BundledClaudeHelper.FindPath());
}
