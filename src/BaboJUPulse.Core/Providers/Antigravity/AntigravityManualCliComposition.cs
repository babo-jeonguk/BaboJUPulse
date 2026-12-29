using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.Antigravity;

/// <summary>
/// The manual Antigravity CLI composition. It owns the explicit executable selection,
/// non-executing trust gate, and manual adapter construction. A legacy passive record never reaches this type.
/// </summary>
internal sealed class AntigravityManualCliComposition
{
    private const string BindingDomain = "antigravity.manual-cli";

    private readonly TimeProvider _timeProvider;
    private readonly IAntigravityCliExecutableProbe? _probe;
    private readonly IAntigravityCliRunner? _runner;

    internal AntigravityManualCliComposition(
        TimeProvider timeProvider,
        IAntigravityCliExecutableProbe? probe,
        IAntigravityCliRunner? runner)
    {
        _timeProvider = timeProvider;
        _probe = probe;
        _runner = runner;
    }

    internal static bool IsManual(IReadOnlyDictionary<string, string> settings) =>
        AntigravityManualCliConfiguration.IsManual(settings);

    internal QuotaEnrollmentResult Enroll(AccountEnrollmentRequest request)
    {
        if (!request.ConsentGranted ||
            _probe is null ||
            !AntigravityManualCliConfiguration.TryReadManualEnrollmentSettings(
                request.ProviderSettings,
                out var executablePath) ||
            AntigravityManualCliConfiguration.IsRejectedExtension(executablePath) ||
            !AntigravityManualCliConfiguration.IsExpectedExecutableName(executablePath))
        {
            return Rejected();
        }

        var check = _probe.Inspect(executablePath);
        if (!check.IsAccepted ||
            check.CanonicalPath is not { } canonicalPath)
        {
            return Rejected();
        }

        return QuotaEnrollmentResult.Success(new QuotaEnrollment(
            AntigravityQuotaProvider.AntigravityProviderId,
            QuotaAuthorizationKind.DelegatedProviderLogin,
            new QuotaSource("Antigravity CLI usage", check.ObservedVersion, QuotaDeliveryMode.OnDemand),
            QuotaBindingMaterial.FromStableParts(
                BindingDomain,
                canonicalPath),
            planLabel: null,
            AntigravityManualCliConfiguration.CreateSettings(check)));
    }

    internal AntigravityManualQuotaProvider CreateProvider(AccountConfiguration configuration)
    {
        if (!string.Equals(
                configuration.ProviderId,
                AntigravityQuotaProvider.AntigravityProviderId.Value,
                StringComparison.Ordinal) ||
            configuration.AuthorizationKind != QuotaAuthorizationKind.DelegatedProviderLogin ||
            _probe is null ||
            _runner is null ||
            !AntigravityManualCliConfiguration.TryReadManualSettings(
                configuration.ProviderSettings,
                out var executablePath))
        {
            throw new ArgumentException(
                "The saved Antigravity manual CLI configuration is invalid.",
                nameof(configuration));
        }

        return new AntigravityManualQuotaProvider(
            executablePath,
            new AntigravityManualExecutableGate(executablePath, _probe),
            _runner,
            _timeProvider);
    }

    private static QuotaEnrollmentResult Rejected() =>
        QuotaEnrollmentResult.Failed(new QuotaReadFailure(QuotaFailureKind.ExecutableRejected));
}
