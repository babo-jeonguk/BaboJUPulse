namespace BaboJUPulse.Core.Quotas;

/// <summary>
/// The verified provider identity and display information obtained during an explicit
/// account enrollment. The binding material stays in memory; only its keyed
/// fingerprint is persisted.
/// </summary>
public sealed record QuotaEnrollment
{
    public QuotaEnrollment(
        ProviderId providerId,
        QuotaAuthorizationKind authorizationKind,
        QuotaSource source,
        QuotaBindingMaterial bindingMaterial,
        string? planLabel)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(bindingMaterial);

        ProviderId = providerId;
        AuthorizationKind = authorizationKind;
        Source = source;
        BindingMaterial = bindingMaterial;
        PlanLabel = FormatPlanLabel(planLabel);
    }

    public ProviderId ProviderId { get; }

    public QuotaAuthorizationKind AuthorizationKind { get; }

    public QuotaSource Source { get; }

    public QuotaBindingMaterial BindingMaterial { get; }

    public string? PlanLabel { get; }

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
