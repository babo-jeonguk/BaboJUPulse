namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>An icon is a resource key of the host.</summary>
public sealed record ProviderEnrollmentText(
    string IconKey,
    string RowSubline,
    IReadOnlyList<EnrollmentFact> Facts,
    string Consent)
{
    public IReadOnlyList<EnrollmentFact> Facts { get; } = Array.AsReadOnly(Facts.ToArray());

    public ProviderNotice? Notice { get; init; }
}
