using BaboJUPulse.Core.SharedDomain.Accounts;

namespace BaboJUPulse.Core.Providers.Antigravity;

/// <summary>
/// The entered values of an Antigravity **Account**. New enrollment selects the explicit
/// manual CLI source and names only the user-chosen executable. The alias is a label, not a
/// verified subscription identity.
/// </summary>
public sealed class AntigravityEnrollmentInput : EnrollmentInput
{
    private readonly string _executablePath;

    public AntigravityEnrollmentInput(string alias, string executablePath)
        : base(alias)
    {
        ArgumentNullException.ThrowIfNull(executablePath);
        _executablePath = executablePath;
    }

    protected override string ConsentRequiredMessage =>
        "Consent is required before BaboJUPulse can enroll the manual CLI source.";

    protected override EnrollmentInputError? CheckValues() =>
        string.IsNullOrWhiteSpace(_executablePath) || !Path.IsPathRooted(_executablePath)
            ? new(
                EnrollmentInputField.ExecutablePath,
                "Select the existing Antigravity CLI executable.")
            : null;

    protected override Dictionary<string, string> CreateSettings() =>
        new(StringComparer.Ordinal)
        {
            [AntigravityManualCliConfiguration.AcquisitionModeKey] =
                AntigravityManualCliConfiguration.ManualMode,
            [AntigravityManualCliConfiguration.ExecutablePathKey] = _executablePath,
        };
}
