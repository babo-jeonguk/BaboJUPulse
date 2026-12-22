using BaboJUPulse.Core.Accounts;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// The provider-local Claude Code context policy. It treats the selected configuration
/// directory as a user-declared local routing and collision boundary. Enrollment and
/// refresh read only directory identity, never its contents, settings, credentials, or
/// authentication state, and never perform a provider request. The setup view separately
/// checks only `statusLine` in its settings file while setup is open.
/// </summary>
internal static class ClaudeCodeContextPolicy
{
    private static readonly ProviderId ClaudeCodeProviderId =
        ClaudeCodeQuotaProvider.ClaudeCodeProviderId;

    internal static bool TryResolveEnrollmentDirectory(
        IReadOnlyDictionary<string, string> settings,
        out string configDirectory,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(false)] out QuotaReadFailure? failure)
    {
        configDirectory = string.Empty;
        failure = null;
        if (!ClaudeCodeConfigDirectory.TryReadStoredDirectory(settings, out var declared))
        {
            failure = new QuotaReadFailure(QuotaFailureKind.ContextRequired);
            return false;
        }

        if (!ClaudeCodeConfigDirectory.TryGetIdentity(declared, out _, out _))
        {
            failure = new QuotaReadFailure(QuotaFailureKind.ContextUnavailable);
            return false;
        }

        configDirectory = declared;
        return true;
    }

    internal static QuotaReadFailure? ValidateEnrollment(
        AccountEnrollmentRequest request,
        IReadOnlyList<AccountConfiguration> existingAccounts,
        QuotaAccountId? rebindAccountId)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(existingAccounts);

        if (!TryResolveEnrollmentDirectory(
            request.ProviderSettings,
            out _,
            out var declaredFailure))
        {
            return declaredFailure;
        }

        _ = ClaudeCodeConfigDirectory.TryGetIdentity(
            request.ProviderSettings[ClaudeCodeConfigDirectory.SettingKey],
            out var requestedIdentity,
            out _);

        foreach (var existing in existingAccounts)
        {
            if (rebindAccountId is { } excluded && existing.AccountId == excluded.Value)
            {
                continue;
            }

            if (!IsClaudeCode(existing))
            {
                continue;
            }

            if (!TryResolveExistingIdentity(existing, out var existingIdentity, out var existingFailure))
            {
                return existingFailure;
            }

            if (string.Equals(requestedIdentity, existingIdentity, StringComparison.Ordinal))
            {
                return new QuotaReadFailure(QuotaFailureKind.DuplicateContext);
            }
        }

        return null;
    }

    internal static QuotaReadFailure? ValidateActivation(
        AccountConfiguration configuration,
        IReadOnlyList<AccountConfiguration> accounts)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(accounts);

        if (!IsClaudeCode(configuration))
        {
            return new QuotaReadFailure(QuotaFailureKind.Unsupported);
        }

        if (!ClaudeCodeConfigDirectory.TryReadStoredDirectory(
            configuration.ProviderSettings,
            out var directory))
        {
            return HasOtherClaudeCodeAccount(configuration, accounts)
                ? new QuotaReadFailure(QuotaFailureKind.ContextRequired)
                : null;
        }

        if (!ClaudeCodeConfigDirectory.TryGetIdentity(directory, out var identity, out _))
        {
            return new QuotaReadFailure(QuotaFailureKind.ContextUnavailable);
        }

        foreach (var existing in accounts)
        {
            if (existing.AccountId == configuration.AccountId || !IsClaudeCode(existing))
            {
                continue;
            }

            if (!ClaudeCodeConfigDirectory.TryReadStoredDirectory(
                existing.ProviderSettings,
                out var existingDirectory))
            {
                // A legacy sibling has no declared context, so the intended routing cannot
                // be established for either record until it is removed and re-enrolled.
                return new QuotaReadFailure(QuotaFailureKind.ContextRequired);
            }

            if (!ClaudeCodeConfigDirectory.TryGetIdentity(
                existingDirectory,
                out var existingIdentity,
                out _))
            {
                // A missing sibling directory is that Account's own failure. It must not
                // block this healthy Account from activating.
                continue;
            }

            if (string.Equals(identity, existingIdentity, StringComparison.Ordinal))
            {
                return new QuotaReadFailure(QuotaFailureKind.DuplicateContext);
            }
        }

        return null;
    }

    private static bool TryResolveExistingIdentity(
        AccountConfiguration configuration,
        out string identity,
        out QuotaReadFailure? failure)
    {
        identity = string.Empty;
        failure = null;
        if (!ClaudeCodeConfigDirectory.TryReadStoredDirectory(
            configuration.ProviderSettings,
            out var directory))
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

    private static bool IsClaudeCode(AccountConfiguration configuration) =>
        string.Equals(configuration.ProviderId, ClaudeCodeProviderId.Value, StringComparison.Ordinal) &&
        configuration.AuthorizationKind == QuotaAuthorizationKind.LocalCapture;

    private static bool HasOtherClaudeCodeAccount(
        AccountConfiguration configuration,
        IReadOnlyList<AccountConfiguration> accounts) =>
        accounts.Any(existing =>
            existing.AccountId != configuration.AccountId && IsClaudeCode(existing));
}
