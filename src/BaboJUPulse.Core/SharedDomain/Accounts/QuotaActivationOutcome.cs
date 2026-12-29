namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>A deferral is not an error: the previous read has not ended within the grace.</summary>
public enum QuotaActivationOutcome
{
    Activated,
    Deferred,
}
