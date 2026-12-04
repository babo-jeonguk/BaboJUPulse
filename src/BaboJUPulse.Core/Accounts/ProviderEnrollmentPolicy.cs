namespace BaboJUPulse.Core.Accounts;

/// <summary>
/// The current provider-local enrollment policy. Codex, OpenCode Go, and Claude Code can
/// have more than one **Account** because their local contexts are independently selected:
/// an existing Codex home, a separately supplied OpenCode Go key, or an explicitly
/// declared Claude Code configuration directory. Antigravity remains one **Account**
/// because its documented local sign-in and settings file do not provide independent
/// concurrent contexts. Unknown Providers fail closed as single-account.
/// The total is an implementation guard, not a provider entitlement.
/// </summary>
public static class ProviderEnrollmentPolicy
{
    public const int MaximumAccounts = 32;

    public static bool AllowsMultipleAccounts(string providerId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        return string.Equals(providerId, "codex", StringComparison.Ordinal) ||
            string.Equals(providerId, "opencode-go", StringComparison.Ordinal) ||
            string.Equals(providerId, "claude-code", StringComparison.Ordinal);
    }
}
