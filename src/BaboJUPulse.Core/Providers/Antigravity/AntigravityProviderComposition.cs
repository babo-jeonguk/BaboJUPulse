using BaboJUPulse.Core.Providers.Shared.PassiveCapture;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.Antigravity;

/// <summary>
/// A record of the earlier passive source is never read. It can only be removed, together with its
/// capture.
/// </summary>
public sealed class AntigravityProviderComposition :
    IProviderLocalStateCleanup,
    IProviderActivationContextValidator,
    IProviderRefreshPolicy
{
    public const string CaptureGenerationKey = "captureGeneration";
    public const string CaptureContextKey = "captureContext";

    private const string BindingDomain = "antigravity.manual-cli";

    private readonly TimeProvider _timeProvider;
    private readonly string? _captureRootDirectory;
    private readonly IAntigravityCliExecutableProbe? _probe;
    private readonly IAntigravityCliRunner? _runner;

    public AntigravityProviderComposition(
        TimeProvider timeProvider,
        string? captureRootDirectory = null,
        IAntigravityCliExecutableProbe? manualProbe = null,
        IAntigravityCliRunner? manualRunner = null)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
        _captureRootDirectory = captureRootDirectory;
        _probe = manualProbe;
        _runner = manualRunner;
    }

    public static ProviderId AntigravityProviderId { get; } = new("antigravity");

    public ProviderId ProviderId => AntigravityProviderId;

    public QuotaRefreshCapability GetRefreshCapability(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return string.Equals(configuration.ProviderId, ProviderId.Value, StringComparison.Ordinal) &&
            AntigravityManualCliConfiguration.IsManual(configuration.ProviderSettings)
            ? QuotaRefreshCapability.ExplicitManual
            : QuotaRefreshCapability.Automatic;
    }

    public Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.FromResult(Enroll(request));
    }

    public IQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        IQuotaBindingVerifier bindingVerifier)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(bindingVerifier);
        if (!string.Equals(configuration.ProviderId, ProviderId.Value, StringComparison.Ordinal) ||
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

    public QuotaReadFailure? ValidateActivationContext(
        AccountConfiguration configuration,
        IReadOnlyList<AccountConfiguration> accounts)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return configuration.AuthorizationKind == QuotaAuthorizationKind.LocalCapture
            ? new QuotaReadFailure(QuotaFailureKind.ContextRequired)
            : null;
    }

    public Task<bool> RemoveLocalStateAsync(
        IReadOnlyDictionary<string, string> providerSettings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(providerSettings);
        return Task.FromResult(
            AntigravityManualCliConfiguration.IsManual(providerSettings) ||
            RemoveCapture(providerSettings, cancellationToken));
    }

    private QuotaEnrollmentResult Enroll(AccountEnrollmentRequest request)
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
            ProviderId,
            QuotaAuthorizationKind.DelegatedProviderLogin,
            new QuotaSource("Antigravity CLI usage", check.ObservedVersion, QuotaDeliveryMode.OnDemand),
            QuotaBindingMaterial.FromStableParts(
                BindingDomain,
                canonicalPath),
            planLabel: null,
            AntigravityManualCliConfiguration.CreateSettings(check)));
    }

    private bool RemoveCapture(
        IReadOnlyDictionary<string, string> settings,
        CancellationToken cancellationToken) =>
        settings.TryGetValue(CaptureGenerationKey, out var generationText) &&
        Guid.TryParseExact(generationText, "D", out var generation) &&
        settings.TryGetValue(CaptureContextKey, out var contextText) &&
        Guid.TryParseExact(contextText, "D", out var contextMarker) &&
        PassiveCaptureCleanup.Remove(
            PassiveCapturePaths.Create(
                _captureRootDirectory ?? PassiveCapturePaths.CreateDefaultRoot(PassiveCaptureLayout.Antigravity),
                generation,
                PassiveCaptureLayout.Antigravity),
            contextMarker,
            cancellationToken);

    private static QuotaEnrollmentResult Rejected() =>
        QuotaEnrollmentResult.Failed(new QuotaReadFailure(QuotaFailureKind.ExecutableRejected));
}
