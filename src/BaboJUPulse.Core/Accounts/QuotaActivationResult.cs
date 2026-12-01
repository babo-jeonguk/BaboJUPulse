namespace BaboJUPulse.Core.Accounts;

/// <summary>
/// Whether a requested account activation actually started a refresh runtime.
/// Deferral is an explicit, non-error outcome used when a previous coordinator's
/// outstanding read has not completed within the bounded activation grace.
/// </summary>
public enum QuotaActivationOutcome
{
    Activated,
    Deferred,
}

/// <summary>
/// Result of an account activation request. A deferred result means no replacement
/// provider read was started and the runtime published the deferred state.
/// </summary>
public sealed record QuotaActivationResult
{
    private QuotaActivationResult(QuotaActivationOutcome outcome) => Outcome = outcome;

    public QuotaActivationOutcome Outcome { get; }

    public bool IsActivated => Outcome == QuotaActivationOutcome.Activated;

    public static QuotaActivationResult Activated { get; } = new(QuotaActivationOutcome.Activated);

    public static QuotaActivationResult Deferred { get; } = new(QuotaActivationOutcome.Deferred);
}
