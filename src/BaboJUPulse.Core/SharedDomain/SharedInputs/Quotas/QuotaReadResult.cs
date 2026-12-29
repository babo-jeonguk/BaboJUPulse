namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// The result of one quota read: either an account-scoped observation or an explicit
/// failure. The two states are never combined.
/// </summary>
public sealed class QuotaReadResult
{
    private QuotaReadResult(QuotaObservation? observation, QuotaReadFailure? failure)
    {
        Observation = observation;
        Failure = failure;
    }

    public QuotaObservation? Observation { get; }

    public QuotaReadFailure? Failure { get; }

    public bool IsSuccess => Observation is not null;

    /// <summary>
    /// The explicit failure, or a transient classification when a provider returned
    /// neither an observation nor a failure.
    /// </summary>
    public QuotaReadFailure FailureOrDefault =>
        Failure ?? new QuotaReadFailure(QuotaFailureKind.Transient);

    public static QuotaReadResult Success(QuotaObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        return new QuotaReadResult(observation, null);
    }

    public static QuotaReadResult Failed(QuotaReadFailure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return new QuotaReadResult(null, failure);
    }
}
