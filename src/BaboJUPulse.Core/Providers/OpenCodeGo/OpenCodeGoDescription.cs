using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.OpenCodeGo;

/// <summary>
/// What shared code needs to know about OpenCode Go.
/// Several **Accounts** are possible because each **Account** uses a separately supplied key.
/// </summary>
public static class OpenCodeGoDescription
{
    public static ProviderDescription Value { get; } = new(OpenCodeGoProvider.ProviderId, "OpenCode Go")
    {
        AllowsMultipleAccounts = true,
        RowWindows = new ProviderRowWindows("rolling", "weekly", "monthly"),
        Enrollment = new ProviderEnrollmentText(
            "EnrollmentIcon.OpenCode",
            "Workspace not verified",
            [
                new EnrollmentFact("EnrollmentIcon.CredentialManager", "Key stored in", "Windows Credential Manager"),
                new EnrollmentFact("EnrollmentIcon.Endpoint", "Key sent to", "opencode.ai/console/api/go/status"),
                new EnrollmentFact("EnrollmentIcon.Endpoint", "If that fails, to", "opencode.ai/inference/go/v1/usage"),
                new EnrollmentFact("Icon.Key", "Key scope", "Prefer restricted Usage: Read"),
                new EnrollmentFact("EnrollmentIcon.Revoke", "Revoke in", "OpenCode Console"),
            ],
            "I consent to store this key in Windows Credential Manager and send it to the OpenCode Console and usage endpoints to read quota.")
        {
            Notice = new ProviderNotice("Workspace not verified", "Alias is not identity"),
        },
    };
}
