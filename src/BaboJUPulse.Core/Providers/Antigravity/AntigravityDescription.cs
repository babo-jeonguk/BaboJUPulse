using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.Antigravity;

/// <summary>
/// What shared code needs to know about Antigravity.
/// Only one **Account** is possible because its documented local sign-in and settings file do
/// not provide independent concurrent contexts.
/// </summary>
public static class AntigravityDescription
{
    public static ProviderDescription Value { get; } = new(AntigravityQuotaProvider.AntigravityProviderId, "Antigravity")
    {
        AccountLabel = "Antigravity (unverified local context)",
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
