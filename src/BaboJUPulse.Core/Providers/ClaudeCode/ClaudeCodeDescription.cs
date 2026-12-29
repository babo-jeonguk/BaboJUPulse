using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.ClaudeCode;

/// <summary>
/// What shared code needs to know about Claude Code.
/// Several **Accounts** are possible because each **Account** uses an
/// explicitly declared configuration directory.
/// </summary>
public static class ClaudeCodeDescription
{
    private static readonly ProviderFailureText ReadFailed = new("Couldn't read limits from Claude Code.");

    private static readonly ProviderFailureText AddAgain =
        new("Remove this account and add it again to read its limits.") { NeedsAddAgain = true };

    public static ProviderDescription Value { get; } = new(ClaudeCodeQuotaProvider.ClaudeCodeProviderId, "Claude Code")
    {
        AccountLabel = "Claude Code (unverified local context)",
        AllowsMultipleAccounts = true,
        UnsupportedStatus = "Claude Code not found",
        FailureTexts = new Dictionary<QuotaFailureKind, ProviderFailureText>
        {
            [QuotaFailureKind.AuthRequired] = new("Sign in to Claude Code with this folder."),
            [QuotaFailureKind.NoSubscriptionQuota] =
                new("Claude Code reports no plan limits. Sign in with this folder, using a Claude subscription."),
            [QuotaFailureKind.Unsupported] = new("Claude Code was not found. Install claude.exe for Windows."),
            [QuotaFailureKind.Transient] = ReadFailed,
            [QuotaFailureKind.Malformed] = ReadFailed,
            [QuotaFailureKind.DuplicateContext] = new("Another account already uses this folder."),
            [QuotaFailureKind.ContextUnavailable] = new("This folder is not available."),
            [QuotaFailureKind.ContextRequired] = AddAgain,
            [QuotaFailureKind.AccountMismatch] = AddAgain,
            [QuotaFailureKind.BindingUnavailable] = AddAgain,
        },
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
