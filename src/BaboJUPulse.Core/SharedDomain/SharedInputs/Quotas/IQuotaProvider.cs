namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// The application-owned provider port. A read obtains the best available observation
/// for one explicitly configured account. It does not require a network refresh and
/// does not expose provider transport, protocol, credential, or request types.
/// </summary>
public interface IQuotaProvider
{
    ProviderId ProviderId { get; }

    Task<QuotaReadResult> ReadQuotaAsync(QuotaAccount account, CancellationToken cancellationToken);
}
