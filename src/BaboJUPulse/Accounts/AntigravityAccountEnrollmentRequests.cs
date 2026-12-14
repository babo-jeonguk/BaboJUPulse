using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas.Antigravity;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Antigravity-specific UI composition. New enrollment selects the explicit manual CLI
/// source and names only the user-chosen executable. The alias is a label, not a verified
/// subscription identity, and no provider call happens during enrollment.
/// </summary>
internal static class AntigravityAccountEnrollmentRequests
{
    internal static AccountEnrollmentRequest Create(
        string alias,
        string executablePath,
        bool consentGranted) =>
        new(
            alias,
            consentGranted,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [AntigravityManualCliConfiguration.AcquisitionModeKey] =
                    AntigravityManualCliConfiguration.ManualMode,
                [AntigravityManualCliConfiguration.ExecutablePathKey] = executablePath,
            });

    internal static string CreateEnrollmentMessage(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var version = ReadSetting(
            configuration,
            AntigravityManualCliConfiguration.ExecutableVersionKey);
        return string.Join(
            Environment.NewLine,
            "The Antigravity account is enrolled as an unverified manual CLI source.",
            string.Empty,
            $"Selected CLI version: {version}",
            string.Empty,
            "Refresh runs the selected CLI once with fixed arguments only after you confirm the current unverified CLI sign-in and that existing Antigravity sessions are closed. It does not poll, retry, install, update, sign in, or make a model request.",
            string.Empty,
            "The CLI owns its own state directory. A same-session sign-in switch cannot be detected; remove and re-enroll after changing the CLI login. The alias is only a label and the result cannot support quota alerts.");
    }

    private static string ReadSetting(AccountConfiguration configuration, string key) =>
        configuration.ProviderSettings.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : "<missing>";
}
