using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Presentation.Enrollment;

/// <summary>
/// One stable Add account provider choice. Selection eligibility is independent from
/// presentation so disabled providers remain visible with a persistent reason.
/// </summary>
public sealed record AddAccountProviderOption(
    ProviderId ProviderId,
    ProviderEnrollmentPresentation Presentation,
    bool CanSelect,
    string Reason);

/// <summary>
/// One coherent Add account availability snapshot derived from an **Account Collection**
/// read, the supported provider set, and the provider-local **Enrollment Reservation**
/// policy. Collection-wide recovery or capacity guidance is separated from per-provider
/// reasons.
/// </summary>
public sealed record AddAccountAvailability(
    IReadOnlyList<AddAccountProviderOption> Options,
    string? StatusMessage,
    bool IsReadOnlyCollection)
{
    public static AddAccountAvailability Loading { get; } = new(
        Array.Empty<AddAccountProviderOption>(),
        StatusMessage: null,
        IsReadOnlyCollection: false);

    public AddAccountProviderOption? FindOption(ProviderId providerId)
    {
        for (var index = 0; index < Options.Count; index++)
        {
            if (Options[index].ProviderId == providerId)
            {
                return Options[index];
            }
        }

        return null;
    }

    public AddAccountProviderOption? FirstSelectable()
    {
        for (var index = 0; index < Options.Count; index++)
        {
            if (Options[index].CanSelect)
            {
                return Options[index];
            }
        }

        return null;
    }
}

/// <summary>
/// Projects one coherent reason-bearing option for each described provider, in catalog
/// order, from a single local collection read. It shares the provider-local policy and
/// never infers "Already added" from a missing or filtered list. Unknown providers are not
/// appended as extra tiles.
/// </summary>
public static class AddAccountAvailabilityProjector
{
    public const string AlreadyAddedReason = "Already added";
    public const string AccountLimitReason = "Limit of 32 accounts reached";
    public const string ReadOnlyCollectionReason = "Account collection unavailable";
    public const string ProviderUnavailableReason = "Provider unavailable";

    internal const string ReadOnlyCollectionRecoveryMessage =
        "The saved account collection needs recovery. Quota monitoring is paused; no account was changed. Exit BaboJUPulse and follow the account recovery guide in the README.";

    private const string AccountLimitMessage =
        "The local limit of 32 configured or recoverable accounts has been reached. Remove an account before adding another.";

    /// <summary>
    /// Reads one coherent availability snapshot for the Add account window from the
    /// current local **Account Collection** and the supported providers. It never enables
    /// a provider from a stale list or mutates local state.
    /// </summary>
    public static async Task<AddAccountAvailability> ReadAsync(
        AccountManager accounts,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        var load = await accounts.ReadSavedCollectionAsync(cancellationToken).ConfigureAwait(false);
        return Project(load, accounts.Providers, accounts.SupportedProviders);
    }

    internal static AddAccountAvailability Project(
        LocalAccountLoadResult load,
        ProviderCatalog providers,
        IReadOnlyList<ProviderId> supportedProviders)
    {
        ArgumentNullException.ThrowIfNull(load);
        ArgumentNullException.ThrowIfNull(providers);
        ArgumentNullException.ThrowIfNull(supportedProviders);

        var supported = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < supportedProviders.Count; index++)
        {
            supported.Add(supportedProviders[index].Value);
        }

        var occupiedProviders = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < load.Accounts.Count; index++)
        {
            occupiedProviders.Add(load.Accounts[index].ProviderId);
        }

        var atAccountLimit = load.Accounts.Count >= LocalAccountStore.MaximumEnrollmentSlots;
        var statusMessage = load.IsReadOnly
            ? ReadOnlyCollectionRecoveryMessage
            : atAccountLimit
                ? AccountLimitMessage
                : null;
        var options = new AddAccountProviderOption[providers.Providers.Count];
        for (var index = 0; index < options.Length; index++)
        {
            var provider = providers.Providers[index];
            var canSelect = false;
            var reason = string.Empty;
            if (!supported.Contains(provider.ProviderId.Value))
            {
                reason = ProviderUnavailableReason;
            }
            else if (load.IsReadOnly)
            {
                reason = ReadOnlyCollectionReason;
            }
            else if (!provider.AllowsMultipleAccounts &&
                     occupiedProviders.Contains(provider.ProviderId.Value))
            {
                reason = AlreadyAddedReason;
            }
            else if (atAccountLimit)
            {
                reason = AccountLimitReason;
            }
            else
            {
                canSelect = true;
            }

            options[index] = new AddAccountProviderOption(
                provider.ProviderId,
                EnrollmentPresentation.Describe(provider),
                canSelect,
                reason);
        }

        return new AddAccountAvailability(
            Array.AsReadOnly(options),
            statusMessage,
            load.IsReadOnly);
    }
}
