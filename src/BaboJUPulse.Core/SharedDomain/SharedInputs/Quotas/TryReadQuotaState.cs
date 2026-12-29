namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// True with a null state confirms that the **Account** is absent. False means that it could not be
/// resolved now: try again later, and neither remove the **Account** nor show an old state.
/// </summary>
public delegate bool TryReadQuotaState(QuotaAccountId accountId, out QuotaAccountState? state);
