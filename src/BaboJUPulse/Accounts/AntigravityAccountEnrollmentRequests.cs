using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas.Antigravity;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Antigravity-specific UI composition. New enrollment selects the explicit manual CLI
/// source and names only the user-chosen executable. The alias is a label, not a verified
/// subscription identity, and no provider call happens during enrollment. Essential
/// manual-refresh guidance is shown before submission; there is no success message box.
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
}
