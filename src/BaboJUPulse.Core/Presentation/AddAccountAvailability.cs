using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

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
/// Projects one coherent reason-bearing four-item provider catalog from a single local
/// collection read. It shares the provider-local policy and never infers "Already added"
/// from a missing or filtered list. Unknown providers are not appended as extra tiles.
/// </summary>
public static class AddAccountAvailabilityProjector
{
    public const string AlreadyAddedReason = "Already added";
    public const string AccountLimitReason = "Limit of 32 accounts reached";
    public const string ReadOnlyCollectionReason = "Account collection unavailable";
    public const string ProviderUnavailableReason = "Provider unavailable";

    private const string CodexProviderId = "codex";
    private const string ClaudeCodeProviderId = "claude-code";
    private const string OpenCodeGoProviderId = "opencode-go";
    private const string AntigravityProviderId = "antigravity";

    private static readonly ProviderId Codex = new(CodexProviderId);
    private static readonly ProviderId Claude = new(ClaudeCodeProviderId);
    private static readonly ProviderId OpenCodeGo = new(OpenCodeGoProviderId);
    private static readonly ProviderId Antigravity = new(AntigravityProviderId);

    /// <summary>
    /// Stable visible order for the four supported provider choices. The order is product
    /// presentation, not enrollment eligibility or persisted collection order.
    /// </summary>
    public static IReadOnlyList<ProviderId> OrderedProviderIds { get; } =
        Array.AsReadOnly([Codex, Claude, OpenCodeGo, Antigravity]);

    public static AddAccountAvailability Project(
        LocalAccountLoadResult load,
        IReadOnlyList<ProviderId> supportedProviders,
        string readOnlyRecoveryMessage,
        string accountLimitMessage)
    {
        ArgumentNullException.ThrowIfNull(load);
        ArgumentNullException.ThrowIfNull(supportedProviders);
        ArgumentException.ThrowIfNullOrWhiteSpace(readOnlyRecoveryMessage);
        ArgumentException.ThrowIfNullOrWhiteSpace(accountLimitMessage);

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

        var atAccountLimit = load.Accounts.Count >= ProviderEnrollmentPolicy.MaximumAccounts;
        var statusMessage = load.IsReadOnly
            ? readOnlyRecoveryMessage
            : atAccountLimit
                ? accountLimitMessage
                : null;
        var options = new AddAccountProviderOption[OrderedProviderIds.Count];
        for (var index = 0; index < OrderedProviderIds.Count; index++)
        {
            var providerId = OrderedProviderIds[index];
            var canSelect = false;
            var reason = string.Empty;
            if (!supported.Contains(providerId.Value))
            {
                reason = ProviderUnavailableReason;
            }
            else if (load.IsReadOnly)
            {
                reason = ReadOnlyCollectionReason;
            }
            else if (providerId == Antigravity &&
                     occupiedProviders.Contains(AntigravityProviderId))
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
                providerId,
                EnrollmentPresentation.Describe(
                    providerId,
                    DisplayFallbackName(providerId),
                    string.Empty),
                canSelect,
                reason);
        }

        return new AddAccountAvailability(
            Array.AsReadOnly(options),
            statusMessage,
            load.IsReadOnly);
    }

    private static string DisplayFallbackName(ProviderId providerId) =>
        providerId == Codex ? "Codex"
        : providerId == Claude ? "Claude Code"
        : providerId == OpenCodeGo ? "OpenCode Go"
        : "Antigravity";
}
