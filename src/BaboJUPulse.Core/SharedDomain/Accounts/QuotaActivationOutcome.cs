namespace BaboJUPulse.Core.SharedDomain.Accounts;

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
