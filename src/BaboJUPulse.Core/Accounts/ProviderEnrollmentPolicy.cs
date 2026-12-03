namespace BaboJUPulse.Core.Accounts;

/// <summary>
/// The current provider-local enrollment policy. Codex and OpenCode Go can have more
/// than one **Account** because their local contexts are independently selected or
/// supplied. The passive-capture Providers remain one **Account** each until separate
/// capture routing is specified. Unknown Providers fail closed as single-account.
/// The total is an implementation guard, not a provider entitlement.
/// </summary>
public static class ProviderEnrollmentPolicy
{
    public const int MaximumAccounts = 32;

    public static bool AllowsMultipleAccounts(string providerId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        return string.Equals(providerId, "codex", StringComparison.Ordinal) ||
            string.Equals(providerId, "opencode-go", StringComparison.Ordinal);
    }
}
