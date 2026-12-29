namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// What a finished read means for the attempt that asked for it: the observation to retain
/// or the failure to show, and whether the account is read again after the usual interval,
/// after a growing backoff, or not at all. It decides only; the coordinator applies it.
/// </summary>
internal readonly record struct QuotaReadOutcome
{
    private QuotaReadOutcome(QuotaObservation observation)
    {
        Observation = observation;
        Status = QuotaRefreshStatus.Ready;
    }

    private QuotaReadOutcome(QuotaReadFailure failure)
    {
        Failure = failure;
        Status = StatusOf(failure.Kind);
        Suspends = failure.Kind is
            QuotaFailureKind.AuthRequired or
            QuotaFailureKind.PermissionDenied or
            QuotaFailureKind.Unsupported or
            QuotaFailureKind.EnrollmentLimitReached or
            QuotaFailureKind.DuplicateContext or
            QuotaFailureKind.ContextRequired or
            QuotaFailureKind.ContextUnavailable or
            QuotaFailureKind.AccountMismatch or
            QuotaFailureKind.BindingUnavailable or
            QuotaFailureKind.Deferred;
        BacksOff = Status == QuotaRefreshStatus.TransientFailure;
    }

    internal QuotaObservation? Observation { get; }

    internal QuotaReadFailure? Failure { get; }

    internal QuotaRefreshStatus Status { get; }

    internal bool Suspends { get; }

    internal bool BacksOff { get; }

    /// <summary>
    /// An observation of another account counts as an account mismatch.
    /// </summary>
    internal static QuotaReadOutcome Of(QuotaReadResult result, QuotaAccount account)
    {
        if (result.Observation is not { } observation)
        {
            return new QuotaReadOutcome(result.FailureOrDefault);
        }

        return observation.Account.AccountId == account.AccountId &&
            observation.Account.ProviderId == account.ProviderId
                ? new QuotaReadOutcome(observation)
                : new QuotaReadOutcome(new QuotaReadFailure(QuotaFailureKind.AccountMismatch));
    }

    private static QuotaRefreshStatus StatusOf(QuotaFailureKind kind) => kind switch
    {
        QuotaFailureKind.AuthRequired => QuotaRefreshStatus.AuthRequired,
        QuotaFailureKind.PermissionDenied => QuotaRefreshStatus.PermissionDenied,
        QuotaFailureKind.Unsupported or
            QuotaFailureKind.EnrollmentLimitReached or
            QuotaFailureKind.ExecutableRejected => QuotaRefreshStatus.Unsupported,
        QuotaFailureKind.DuplicateContext or
            QuotaFailureKind.ContextRequired or
            QuotaFailureKind.ContextUnavailable => QuotaRefreshStatus.ContextUnavailable,
        QuotaFailureKind.AccountMismatch => QuotaRefreshStatus.AccountMismatch,
        QuotaFailureKind.BindingUnavailable => QuotaRefreshStatus.BindingUnavailable,
        QuotaFailureKind.Deferred => QuotaRefreshStatus.Deferred,
        QuotaFailureKind.NotAvailable => QuotaRefreshStatus.WaitingForData,
        QuotaFailureKind.IdentityUnavailable => QuotaRefreshStatus.IdentityUnavailable,
        QuotaFailureKind.Conflict => QuotaRefreshStatus.Conflict,
        QuotaFailureKind.Malformed => QuotaRefreshStatus.Malformed,
        QuotaFailureKind.NoSubscriptionQuota => QuotaRefreshStatus.NoSubscriptionQuota,
        QuotaFailureKind.ProviderError => QuotaRefreshStatus.ProviderError,
        _ => QuotaRefreshStatus.TransientFailure,
    };
}
