using System.Collections.ObjectModel;

namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// The verified provider identity and display information obtained during an explicit
/// account enrollment. The binding material stays in memory; only its keyed
/// fingerprint is persisted. Provider settings are opaque to shared account code.
/// </summary>
public sealed record QuotaEnrollment
{
    public QuotaEnrollment(
        ProviderId providerId,
        QuotaAuthorizationKind authorizationKind,
        QuotaSource source,
        QuotaBindingMaterial bindingMaterial,
        string? planLabel,
        IReadOnlyDictionary<string, string>? providerSettings = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(bindingMaterial);

        ProviderId = providerId;
        AuthorizationKind = authorizationKind;
        Source = source;
        BindingMaterial = bindingMaterial;
        PlanLabel = FormatPlanLabel(planLabel);
        ProviderSettings = CopySettings(providerSettings);
    }

    public ProviderId ProviderId { get; }

    public QuotaAuthorizationKind AuthorizationKind { get; }

    public QuotaSource Source { get; }

    public QuotaBindingMaterial BindingMaterial { get; }

    public string? PlanLabel { get; }

    public IReadOnlyDictionary<string, string> ProviderSettings { get; }

    private static ReadOnlyDictionary<string, string> CopySettings(IReadOnlyDictionary<string, string>? settings)
    {
        if (settings is null || settings.Count == 0)
        {
            return new ReadOnlyDictionary<string, string>(
                new Dictionary<string, string>(StringComparer.Ordinal));
        }

        return new ReadOnlyDictionary<string, string>(
            new Dictionary<string, string>(settings, StringComparer.Ordinal));
    }

    private static string? FormatPlanLabel(string? planLabel)
    {
        if (string.IsNullOrWhiteSpace(planLabel))
        {
            return null;
        }

        var trimmed = planLabel.Trim();
        return trimmed.Length > QuotaObservation.MaximumPlanLabelLength
            ? trimmed[..QuotaObservation.MaximumPlanLabelLength]
            : trimmed;
    }
}
