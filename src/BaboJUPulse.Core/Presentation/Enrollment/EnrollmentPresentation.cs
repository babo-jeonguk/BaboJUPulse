using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Presentation.Enrollment;

/// <summary>
/// The cardinality pill describes the provider's policy, not the number of enrolled Accounts.
/// </summary>
public sealed record ProviderEnrollmentPresentation(
    ProviderId ProviderId,
    string ProviderIconKey,
    string DisplayName,
    string RowSubline,
    bool HasNotice,
    string NoticeTitle,
    string NoticeSupport,
    string CardinalityPill,
    IReadOnlyList<EnrollmentFact> Facts,
    string Consent);

public static class EnrollmentPresentation
{
    public static ProviderEnrollmentPresentation Describe(ProviderDescription provider)
    {
        ArgumentNullException.ThrowIfNull(provider);

        var enrollment = provider.Enrollment;
        return new ProviderEnrollmentPresentation(
            provider.ProviderId,
            enrollment.IconKey,
            provider.Name,
            enrollment.RowSubline,
            enrollment.Notice is not null,
            enrollment.Notice?.Title ?? string.Empty,
            enrollment.Notice?.Support ?? string.Empty,
            provider.AllowsMultipleAccounts ? "Multiple accounts" : "One account",
            enrollment.Facts,
            enrollment.Consent);
    }
}
