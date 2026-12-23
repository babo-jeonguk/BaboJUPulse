using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Claude Code-specific UI composition. It maps enrollment input to the shared request.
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
}
