using BaboJUPulse.Core.Accounts;

namespace BaboJUPulse.Core.Quotas.Antigravity;

/// <summary>
/// The manual Antigravity CLI composition. It owns the explicit executable selection,
/// non-executing trust gate, publisher/version support boundary, and manual adapter
/// construction. A legacy passive record never reaches this type.
/// </summary>
internal sealed class AntigravityManualCliComposition
{
    private const string BindingDomain = "antigravity.manual-cli";

    private readonly TimeProvider _timeProvider;
    private readonly IAntigravityCliExecutableProbe? _probe;
    private readonly IAntigravityProcessPreflight? _preflight;
    private readonly IAntigravityCliRunner? _runner;

    internal AntigravityManualCliComposition(
        TimeProvider timeProvider,
        IAntigravityCliExecutableProbe? probe,
        IAntigravityProcessPreflight? preflight,
        IAntigravityCliRunner? runner)
    {
        _timeProvider = timeProvider;
        _probe = probe;
        _preflight = preflight;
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
            AntigravityManualCliConfiguration.IsRejectedExtension(executablePath))
        {
            return Rejected();
        }

        var check = _probe.Inspect(executablePath);
        if (!check.IsAccepted ||
            check.CanonicalPath is not { } canonicalPath ||
            check.ReleaseVersion is not { } version ||
            check.Sha256 is not { } sha256 ||
            !string.Equals(
                version,
                AntigravityManualCliConfiguration.SupportedVersion,
                StringComparison.Ordinal) ||
            !AntigravityManualCliConfiguration.IsValidSha256(sha256))
        {
            return Rejected();
        }

        return QuotaEnrollmentResult.Success(new QuotaEnrollment(
            AntigravityQuotaProvider.AntigravityProviderId,
            QuotaAuthorizationKind.DelegatedProviderLogin,
            new QuotaSource("Antigravity CLI usage", version, QuotaDeliveryMode.OnDemand),
            QuotaBindingMaterial.FromStableParts(
                BindingDomain,
                canonicalPath,
                sha256.ToUpperInvariant()),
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
            _preflight is null ||
            _runner is null ||
            !AntigravityManualCliConfiguration.TryReadManualSettings(
                configuration.ProviderSettings,
                out var executablePath,
                out var sha256,
                out var version) ||
            !string.Equals(
                version,
                AntigravityManualCliConfiguration.SupportedVersion,
                StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "The saved Antigravity manual CLI configuration is invalid.",
                nameof(configuration));
        }

        return new AntigravityManualQuotaProvider(
            executablePath,
            version,
            new AntigravityManualExecutableGate(executablePath, sha256, version, _probe),
            _preflight,
            _runner,
            _timeProvider);
    }

    private static QuotaEnrollmentResult Rejected() =>
        QuotaEnrollmentResult.Failed(new QuotaReadFailure(QuotaFailureKind.ExecutableRejected));
}
