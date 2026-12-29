using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Presentation.Enrollment;

/// <summary>
/// Immutable presentation for one provider in the Add account window and standalone
/// enrollment wrappers. The text comes from the provider's own description. The
/// account-cardinality pill describes policy capability, not the number of enrolled Accounts.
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

/// <summary>
/// Turns a provider's description into the Add account presentation. Availability and
/// reasons remain owned by the availability projector and coordinator.
/// </summary>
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
