namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// What shared code needs to know about Claude Code.
/// Several **Accounts** are possible because each **Account** uses an
/// explicitly declared configuration directory.
/// </summary>
public static class ClaudeCodeDescription
{
    public static ProviderDescription Value { get; } = new(ClaudeCodeQuotaProvider.ClaudeCodeProviderId, "Claude Code")
    {
        AccountLabel = "Claude Code (unverified local context)",
        AllowsMultipleAccounts = true,
        Enrollment = new ProviderEnrollmentText(
            "EnrollmentIcon.Claude",
            "Local claude.exe",
            [
                new EnrollmentFact("EnrollmentIcon.Executable", "Runs", "claude.exe, only while reading"),
                new EnrollmentFact("EnrollmentIcon.Endpoint", "Contacts", "Anthropic, through your Claude Code login"),
                new EnrollmentFact("EnrollmentIcon.Account", "Reads", "Plan limits of the folder's sign-in"),
                new EnrollmentFact("EnrollmentIcon.CredentialManager", "Stores", "Alias, folder path, and a keyed fingerprint"),
                new EnrollmentFact("EnrollmentIcon.NoLaunch", "Never touches", "Logins, settings, transcripts"),
            ],
            "I consent to start claude.exe with this folder now, every 10 minutes, and on Refresh to read its plan limits."),
    };
}
