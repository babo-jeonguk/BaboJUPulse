using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// Shared conservative policy for quota meters, status tones, compact account statuses,
/// and unverified-context indicators.
/// </summary>
internal static class QuotaPresentationPolicy
{
    private static readonly ProviderId Codex = new("codex");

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
        if (IsDisabledWithoutFailure(state, isEnabled))
        {
            return PresentationTone.Stale;
        }

        if (state.Status is QuotaRefreshStatus.AccountMismatch or QuotaRefreshStatus.Conflict)
        {
            return PresentationTone.Critical;
        }

        if (state.Status == QuotaRefreshStatus.Refreshing)
        {
            return PresentationTone.Normal;
        }

        if (state.IsStale && !HasNewerFailure(state))
        {
            return PresentationTone.Stale;
        }

        switch (state.Status)
        {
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

        if (state.Status is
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
                QuotaRefreshStatus.WaitingForData => PresentationTone.Normal,
            _ => PresentationTone.Stale,
        };
    }

    internal static string FormatCompactAccountStatus(QuotaAccountState state, bool isEnabled)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (IsDisabledWithoutFailure(state, isEnabled))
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

        if (state.Status == QuotaRefreshStatus.Refreshing)
        {
            return "Refreshing";
        }

        if (state.IsStale && !HasNewerFailure(state))
        {
            return "Stale";
        }

        return state.Status switch
        {
            QuotaRefreshStatus.NotChecked => "Not checked",
            QuotaRefreshStatus.Waiting or QuotaRefreshStatus.WaitingForData =>
                state.IsExplicitManual ? "Not checked" : "Waiting",
            QuotaRefreshStatus.Refreshing => "Refreshing",
            QuotaRefreshStatus.Ready => state.IsExplicitManual ? "Current (unverified)" : "Current",
            QuotaRefreshStatus.Stale => "Stale",
            QuotaRefreshStatus.AuthRequired => "Sign-in required",
            QuotaRefreshStatus.PermissionDenied => "Permission denied",
            QuotaRefreshStatus.Unsupported =>
                state.IsExplicitManual &&
                state.Failure?.Kind == QuotaFailureKind.ExecutableRejected
                    ? "Re-add account"
                    : state.Account.ProviderId == ClaudeCodeFailureText.ClaudeCode
                        ? "Claude Code not found"
                        : "Unsupported",
            QuotaRefreshStatus.TransientFailure =>
                state.IsExplicitManual ? "Refresh failed" : "Retrying",
            QuotaRefreshStatus.Malformed => "Malformed",
            QuotaRefreshStatus.IdentityUnavailable => "Identity unavailable",
            QuotaRefreshStatus.BindingUnavailable => "Binding unavailable",
            QuotaRefreshStatus.ActivationDeferred => "Deferred",
            QuotaRefreshStatus.Deferred => "Paused",
            QuotaRefreshStatus.ContextUnavailable =>
                ClaudeCodeFailureText.NeedsAddAgain(state) ? "Re-add account" : "Context unavailable",
            QuotaRefreshStatus.NoSubscriptionQuota => "No subscription quota",
            QuotaRefreshStatus.ProviderError => "Provider error",
            QuotaRefreshStatus.PreflightRejected => "Close sessions",
            _ => "Unavailable",
        };
    }

    private static bool IsDisabledWithoutFailure(QuotaAccountState state, bool isEnabled) =>
        !isEnabled &&
        state.Failure is null &&
        state.Status is not (
            QuotaRefreshStatus.BindingUnavailable or
            QuotaRefreshStatus.ActivationDeferred or
            QuotaRefreshStatus.ContextUnavailable);

    private static bool HasNewerFailure(QuotaAccountState state)
    {
        if (state.Failure is null || state.Failure.Kind == QuotaFailureKind.NotAvailable)
        {
            return false;
        }

        if (state.Observation is not { } observation)
        {
            return true;
        }

        return state.LastAttemptAt is { } attemptAt && attemptAt > observation.AcquiredAt;
    }

    internal static bool HasUnverifiedContext(QuotaAccountState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Account.AuthorizationKind == QuotaAuthorizationKind.LocalCapture ||
            state.IsExplicitManual;
    }

    /// <summary>Only Codex can confirm that a new sign-in belongs to the same account.</summary>
    internal static bool CanRebind(QuotaAccountState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Account.ProviderId == Codex &&
            state.Account.AuthorizationKind == QuotaAuthorizationKind.DelegatedProviderLogin &&
            !state.IsExplicitManual;
    }
}
