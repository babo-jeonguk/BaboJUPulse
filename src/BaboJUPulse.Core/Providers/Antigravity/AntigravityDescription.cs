using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.Antigravity;

/// <summary>
/// One **Account** only: the local sign-in and settings file give no independent concurrent contexts.
/// </summary>
public static class AntigravityDescription
{
    public static ProviderDescription Value { get; } = new(AntigravityProviderComposition.AntigravityProviderId, "Antigravity")
    {
        AccountLabel = "Antigravity (unverified local context)",
        FailureTexts = new Dictionary<QuotaFailureKind, ProviderFailureText>
        {
            [QuotaFailureKind.ContextRequired] =
                new("Remove this account and add it again to read its limits.") { NeedsAddAgain = true },
        },
        Enrollment = new ProviderEnrollmentText(
            "EnrollmentIcon.Antigravity",
            "CLI sign-in not verified",
            [
                new EnrollmentFact("EnrollmentIcon.Executable", "Runs", "Once per Refresh"),
                new EnrollmentFact("EnrollmentIcon.CredentialManager", "Accepts", "Google-signed antigravity.exe or agy.exe"),
                new EnrollmentFact("EnrollmentIcon.NoLaunch", "Never reads", "Credentials or transcripts"),
                new EnrollmentFact("EnrollmentIcon.SignIn", "New login or path", "Remove, then add again"),
            ],
            "I consent to inspect this executable now and run its fixed quota command once each time I select Refresh.")
        {
            Notice = new ProviderNotice("CLI sign-in not verified", "Current sign-in only"),
        },
    };
}
