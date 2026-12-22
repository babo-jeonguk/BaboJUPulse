using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// Shared conservative policy for quota meters, status tones, compact account statuses,
/// and unverified-context indicators.
/// </summary>
internal static class QuotaPresentationPolicy
{
    private const string ClaudeCodeProviderId = "claude-code";

    internal static bool CanShowCurrentMeters(QuotaAccountState state, bool isEnabled)
    {
        ArgumentNullException.ThrowIfNull(state);
        return isEnabled &&
            state.Status == QuotaRefreshStatus.Ready &&
            state.Observation is not null &&
            state.Failure is null &&
            !state.IsStale &&
            !state.IsSuspended;
    }

    internal static PresentationTone GetAccountStatusTone(QuotaAccountState state, bool isEnabled)
    {
        ArgumentNullException.ThrowIfNull(state);

        switch (state.Status)
        {
            case QuotaRefreshStatus.AccountMismatch:
            case QuotaRefreshStatus.Conflict:
            case QuotaRefreshStatus.Malformed:
            case QuotaRefreshStatus.AuthRequired:
            case QuotaRefreshStatus.BindingUnavailable:
            case QuotaRefreshStatus.ProviderError:
            case QuotaRefreshStatus.ContextUnavailable:
                return PresentationTone.Critical;
            case QuotaRefreshStatus.PermissionDenied:
            case QuotaRefreshStatus.PreflightRejected:
            case QuotaRefreshStatus.IdentityUnavailable:
            case QuotaRefreshStatus.TransientFailure:
            case QuotaRefreshStatus.Unsupported:
            case QuotaRefreshStatus.NoSubscriptionQuota:
                return PresentationTone.Caution;
        }

        if ((!isEnabled && state.Failure is null) ||
            state.IsStale ||
            state.Status is
                QuotaRefreshStatus.Stale or
                QuotaRefreshStatus.Deferred or
                QuotaRefreshStatus.ActivationDeferred)
        {
            return PresentationTone.Stale;
        }

        return state.Status switch
        {
            QuotaRefreshStatus.Ready => PresentationTone.Healthy,
            QuotaRefreshStatus.NotChecked or
                QuotaRefreshStatus.Waiting or
                QuotaRefreshStatus.WaitingForData or
                QuotaRefreshStatus.Refreshing => PresentationTone.Normal,
            _ => PresentationTone.Stale,
        };
    }

    internal static string FormatCompactAccountStatus(QuotaAccountState state, bool isEnabled)
    {
        ArgumentNullException.ThrowIfNull(state);

        if (!isEnabled &&
            (state.Failure is null || HasNeverConnectedClaudeCodeCapture(state)) &&
            state.Status is not (
                QuotaRefreshStatus.BindingUnavailable or
                QuotaRefreshStatus.ActivationDeferred or
                QuotaRefreshStatus.ContextUnavailable))
        {
            return "Disabled";
        }

        if (state.Status == QuotaRefreshStatus.AccountMismatch)
        {
            return "Account mismatch";
        }

        if (state.Status == QuotaRefreshStatus.Conflict)
        {
            return "Conflict";
        }

        if (state.IsStale)
        {
            return "Stale";
        }

        if (CanFinishSetup(state, isEnabled))
        {
            return "Not connected";
        }

        return state.Status switch
        {
            QuotaRefreshStatus.NotChecked => "Not checked",
            QuotaRefreshStatus.Waiting or QuotaRefreshStatus.WaitingForData =>
                state.RequiresManualRefreshConfirmation ? "Not checked" : "Waiting",
            QuotaRefreshStatus.Refreshing => "Refreshing",
            QuotaRefreshStatus.Ready => state.RequiresManualRefreshConfirmation ? "Current (unverified)" : "Current",
            QuotaRefreshStatus.Stale => "Stale",
            QuotaRefreshStatus.AuthRequired => "Sign-in required",
            QuotaRefreshStatus.PermissionDenied => "Permission denied",
            QuotaRefreshStatus.Unsupported => "Unsupported",
            QuotaRefreshStatus.TransientFailure =>
                state.RequiresManualRefreshConfirmation ? "Refresh failed" : "Retrying",
            QuotaRefreshStatus.Malformed => "Malformed",
            QuotaRefreshStatus.IdentityUnavailable => "Identity unavailable",
            QuotaRefreshStatus.BindingUnavailable => "Binding unavailable",
            QuotaRefreshStatus.ActivationDeferred => "Deferred",
            QuotaRefreshStatus.Deferred => "Paused",
            QuotaRefreshStatus.ContextUnavailable => "Context unavailable",
            QuotaRefreshStatus.NoSubscriptionQuota => "No subscription quota",
            QuotaRefreshStatus.ProviderError => "Provider error",
            QuotaRefreshStatus.PreflightRejected => "Close sessions",
            _ => "Unavailable",
        };
    }

    internal static bool HasUnverifiedContext(QuotaAccountState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Account.AuthorizationKind == QuotaAuthorizationKind.LocalCapture ||
            state.RequiresManualRefreshConfirmation;
    }

    internal static bool HasNeverConnectedClaudeCodeCapture(QuotaAccountState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return string.Equals(state.Account.ProviderId.Value, ClaudeCodeProviderId, StringComparison.Ordinal) &&
            state.Account.AuthorizationKind == QuotaAuthorizationKind.LocalCapture &&
            state.Observation is null &&
            state.Failure is { Kind: QuotaFailureKind.NotAvailable } &&
            !state.IsStale &&
            !state.IsSuspended &&
            state.Status is QuotaRefreshStatus.WaitingForData or QuotaRefreshStatus.Refreshing;
    }

    internal static bool CanFinishSetup(QuotaAccountState state, bool isEnabled)
    {
        ArgumentNullException.ThrowIfNull(state);
        return isEnabled && HasNeverConnectedClaudeCodeCapture(state);
    }
}
