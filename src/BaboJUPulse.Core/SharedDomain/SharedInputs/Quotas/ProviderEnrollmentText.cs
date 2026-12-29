namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// What the user reads before adding an **Account** of one **Provider**: the row, the
/// Details facts, and the one consent sentence. An icon is a resource key of the host.
/// </summary>
public sealed record ProviderEnrollmentText(
    string IconKey,
    string RowSubline,
    IReadOnlyList<EnrollmentFact> Facts,
    string Consent)
{
    public IReadOnlyList<EnrollmentFact> Facts { get; } = Array.AsReadOnly(Facts.ToArray());

    public ProviderNotice? Notice { get; init; }
}
