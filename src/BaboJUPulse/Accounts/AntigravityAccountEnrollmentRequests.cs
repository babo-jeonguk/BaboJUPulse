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
        return string.Join(
            Environment.NewLine,
            "The Antigravity account is enrolled as an unverified manual CLI source.",
            string.Empty,
            "Enrollment inspected and approved the selected signed Windows x64 executable without starting it. Refresh rechecks that the file still matches the approved binary.",
            "If the executable is replaced or changes, Refresh fails closed; remove and re-enroll the account to approve the new binary.",
            string.Empty,
            "Refresh runs the selected CLI once with fixed arguments only after you confirm the current unverified CLI sign-in and that existing Antigravity sessions are closed. It does not poll, retry, install, update, sign in, or make a model request.",
            string.Empty,
            "The CLI owns its own state directory. A same-session sign-in switch cannot be detected; remove and re-enroll after changing the CLI login. The alias is only a label and the result cannot support quota alerts.");
    }
}
