namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>Returns the best available observation, which does not require a network request.</summary>
public interface IQuotaProvider
{
    ProviderId ProviderId { get; }

    Task<QuotaReadResult> ReadQuotaAsync(QuotaAccount account, CancellationToken cancellationToken);
}
