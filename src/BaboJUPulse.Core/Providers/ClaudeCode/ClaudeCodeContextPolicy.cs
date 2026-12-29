using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.ClaudeCode;

/// <summary>
/// Keeps one account per Claude Code configuration folder. It compares directory
/// identities only and never reads a folder's contents. Accounts saved by an earlier
/// release read a status line capture; they must be added again and never block a folder.
/// </summary>
internal static class ClaudeCodeContextPolicy
{
    internal static bool IsDirectRead(AccountConfiguration configuration) =>
        string.Equals(
            configuration.ProviderId,
            ClaudeCodeQuotaProvider.ClaudeCodeProviderId.Value,
            StringComparison.Ordinal) &&
        configuration.AuthorizationKind == QuotaAuthorizationKind.DelegatedProviderLogin;

    internal static QuotaReadFailure? ValidateEnrollment(
        AccountEnrollmentRequest request,
        IReadOnlyList<AccountConfiguration> existingAccounts,
        QuotaAccountId? rebindAccountId)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(existingAccounts);

        if (!TryGetIdentity(request.ProviderSettings, out var requested, out var failure))
        {
            return failure;
        }

        foreach (var existing in existingAccounts)
        {
            if (existing.AccountId == rebindAccountId?.Value || !IsDirectRead(existing))
            {
                continue;
            }

            if (!TryGetIdentity(existing.ProviderSettings, out var identity, out var existingFailure))
            {
                return existingFailure;
            }

            if (string.Equals(requested, identity, StringComparison.Ordinal))
            {
                return new QuotaReadFailure(QuotaFailureKind.DuplicateContext);
            }
        }

        return null;
    }

    /// <summary>
    /// Rechecks a saved account before it starts. A folder that disappeared or that another
    /// account also names is this account's own failure; the record stays, so the folder can
    /// be restored or the account removed.
    /// </summary>
    internal static QuotaReadFailure? ValidateActivation(
        AccountConfiguration configuration,
        IReadOnlyList<AccountConfiguration> accounts)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(accounts);

        if (!IsDirectRead(configuration))
        {
            return new QuotaReadFailure(QuotaFailureKind.ContextRequired);
        }

        if (!TryGetIdentity(configuration.ProviderSettings, out var identity, out var failure))
        {
            return failure;
        }

        // A sibling whose folder is unavailable reports that itself; it must not block this
        // healthy account.
        var isShared = accounts.Any(existing =>
            existing.AccountId != configuration.AccountId &&
            IsDirectRead(existing) &&
            TryGetIdentity(existing.ProviderSettings, out var sibling, out _) &&
            string.Equals(identity, sibling, StringComparison.Ordinal));
        return isShared ? new QuotaReadFailure(QuotaFailureKind.DuplicateContext) : null;
    }

    private static bool TryGetIdentity(
        IReadOnlyDictionary<string, string> settings,
        out string identity,
        out QuotaReadFailure? failure)
    {
        identity = string.Empty;
        failure = null;
        if (!ClaudeCodeConfigDirectory.TryReadStoredDirectory(settings, out var directory))
        {
            failure = new QuotaReadFailure(QuotaFailureKind.ContextRequired);
            return false;
        }

        if (!ClaudeCodeConfigDirectory.TryGetIdentity(directory, out identity, out _))
        {
            failure = new QuotaReadFailure(QuotaFailureKind.ContextUnavailable);
            return false;
        }

        return true;
    }
}
