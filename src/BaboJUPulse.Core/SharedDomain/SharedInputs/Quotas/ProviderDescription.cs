using System.Collections.ObjectModel;

namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

public sealed class ProviderDescription
{
    public ProviderDescription(ProviderId providerId, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ProviderId = providerId;
        Name = name;
        AccountLabel = name;
    }

    public ProviderId ProviderId { get; }

    public string Name { get; }

    /// <summary>The name where the user must also see that the context is unverified.</summary>
    public string AccountLabel { get; init; }

    /// <summary>False by default, so that an unknown **Provider** fails closed.</summary>
    public bool AllowsMultipleAccounts { get; init; }

    /// <summary>Whether a new sign-in can be confirmed to belong to the same account.</summary>
    public bool CanConfirmSameAccount { get; init; }

    /// <summary>Null when the row picks its two meters from the reported windows.</summary>
    public ProviderRowWindows? RowWindows { get; init; }

    /// <summary>A missing kind uses the shared sentence.</summary>
    public IReadOnlyDictionary<QuotaFailureKind, ProviderFailureText> FailureTexts
    {
        get;
        init => field = new Dictionary<QuotaFailureKind, ProviderFailureText>(value).AsReadOnly();
    } = ReadOnlyDictionary<QuotaFailureKind, ProviderFailureText>.Empty;

    /// <summary>The row status when a read is unsupported, or null for the shared one.</summary>
    public string? UnsupportedStatus { get; init; }

    public ProviderEnrollmentText Enrollment { get; init; } =
        new("Icon.Settings", "One account in this release.", [], string.Empty);

    public static ProviderDescription Unknown(ProviderId providerId) => new(providerId, providerId.Value);
}
