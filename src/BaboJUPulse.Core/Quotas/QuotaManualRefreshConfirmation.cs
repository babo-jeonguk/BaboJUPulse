namespace BaboJUPulse.Core.Quotas;

/// <summary>
/// A one-time admission token for an explicit manual quota acquisition. It is issued by
/// the Account runtime only after the user confirms the current unverified CLI context and
/// the sessions-closed condition. The token is bound to one runtime coordinator generation
/// and one local Account, so a stale token from before a disable, replacement, removal, or
/// re-enrollment cannot admit a later acquisition. It is never persisted or reused.
/// </summary>
public sealed class QuotaManualRefreshConfirmation
{
    internal QuotaManualRefreshConfirmation(
        object coordinatorScope,
        QuotaAccountId accountId)
    {
        ArgumentNullException.ThrowIfNull(coordinatorScope);
        CoordinatorScope = coordinatorScope;
        AccountId = accountId;
    }

    internal object CoordinatorScope { get; }

    public QuotaAccountId AccountId { get; }
}
