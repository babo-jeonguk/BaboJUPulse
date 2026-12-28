namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// Reads the authoritative current state for one local Account. A true result with a
/// null state is a confirmed absence; false means the owner could not resolve the
/// account transiently and the caller must retry later rather than removing or replaying
/// an old payload.
/// </summary>
public delegate bool TryReadQuotaState(QuotaAccountId accountId, out QuotaAccountState? state);
