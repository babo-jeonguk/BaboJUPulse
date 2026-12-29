using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Presentation.Enrollment;

/// <summary>A provider that cannot be chosen stays visible with its reason.</summary>
public sealed record AddAccountProviderOption(
    ProviderId ProviderId,
    ProviderEnrollmentPresentation Presentation,
    bool CanSelect,
    string Reason);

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

public static class AddAccountAvailabilityProjector
{
    public const string AlreadyAddedReason = "Already added";
    public const string AccountLimitReason = "Limit of 32 accounts reached";
    public const string ReadOnlyCollectionReason = "Account collection unavailable";
    public const string ProviderUnavailableReason = "Provider unavailable";

    private const string AccountLimitMessage =
        "The local limit of 32 configured or recoverable accounts has been reached. Remove an account before adding another.";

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
            ? AccountFailureText.ReadOnlyCollectionRecoveryMessage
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
