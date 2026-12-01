using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas.Codex;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Codex-specific UI composition. It maps the dialog and saved configuration to the
/// provider-independent enrollment request; shared account code never reads these keys.
/// </summary>
internal static class CodexAccountEnrollmentRequests
{
    internal static AccountEnrollmentRequest Create(
        string executablePath,
        string? codexHome,
        string alias,
        bool consentGranted)
    {
        var settings = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [CodexProviderComposition.ExecutablePathKey] = executablePath,
        };

        if (!string.IsNullOrWhiteSpace(codexHome))
        {
            settings[CodexProviderComposition.CodexHomeKey] = codexHome;
        }

        return new AccountEnrollmentRequest(alias, consentGranted, settings);
    }

    internal static AccountEnrollmentRequest FromConfiguration(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return new AccountEnrollmentRequest(
            configuration.Alias,
            consentGranted: true,
            configuration.ProviderSettings);
    }

    internal static string? GetExecutablePath(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return configuration.ProviderSettings.TryGetValue(
            CodexProviderComposition.ExecutablePathKey,
            out var value)
            ? value
            : null;
    }

    internal static string? GetCodexHome(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return configuration.ProviderSettings.TryGetValue(
            CodexProviderComposition.CodexHomeKey,
            out var value)
            ? value
            : null;
    }
}
