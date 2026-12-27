namespace BaboJUPulse.Core.Quotas;

/// <summary>
/// The constant facts that shared code needs about one **Provider**. Each provider folder
/// defines its own description, so shared code never decides by provider identifier. The
/// names are display choices, not verified identity or capability claims.
/// </summary>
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

    /// <summary>
    /// Whether several **Accounts** can exist, because each has an independently selected
    /// local context. The default is one, so an unknown **Provider** fails closed.
    /// </summary>
    public bool AllowsMultipleAccounts { get; init; }

    public ProviderEnrollmentText Enrollment { get; init; } =
        new("Icon.Settings", "One account in this release.", [], string.Empty);

    /// <summary>The conservative description of a **Provider** that is not in the catalog.</summary>
    public static ProviderDescription Unknown(ProviderId providerId) => new(providerId, providerId.Value);
}
