using BaboJUPulse.Core.Accounts;

namespace BaboJUPulse.Core.Quotas.Antigravity;

/// <summary>
/// Antigravity-specific composition. New enrollment selects the explicit manual CLI
/// source; a legacy passive record keeps its original local capture behavior. The shared
/// account code sees only the provider composition contract and never learns which
/// acquisition mode a record uses.
/// </summary>
public sealed class AntigravityProviderComposition :
    IProviderLocalStateEnrollment,
    IProviderLocalStateCleanup,
    IProviderRefreshPolicy
{
    public const string CaptureGenerationKey = "captureGeneration";
    public const string CaptureContextKey = "captureContext";
    public const string IdentitySaltKey = "identitySalt";
    public const string IdentityMarkerKey = "identityMarker";
    public const string IntendedEmailKey = "intendedEmail";

    private readonly AntigravityPassiveComposition _passive;
    private readonly AntigravityManualCliComposition _manual;

    public AntigravityProviderComposition(
        TimeProvider timeProvider,
        string? captureRootDirectory = null,
        IAntigravityCliExecutableProbe? manualProbe = null,
        IAntigravityProcessPreflight? manualPreflight = null,
        IAntigravityCliRunner? manualRunner = null)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _passive = new AntigravityPassiveComposition(timeProvider, captureRootDirectory);
        _manual = new AntigravityManualCliComposition(
            timeProvider,
            manualProbe,
            manualPreflight,
            manualRunner);
    }

    public ProviderId ProviderId => AntigravityQuotaProvider.AntigravityProviderId;

    /// <summary>
    /// Validates and normalizes the intended account email for the legacy passive mode.
    /// The value is transient UI input and is never persisted.
    /// </summary>
    public static bool TryNormalizeIntendedEmail(string? value, out string normalized) =>
        AntigravityIdentityMarker.TryNormalizeEmail(value, out normalized);

    public QuotaRefreshCapability GetRefreshCapability(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return string.Equals(configuration.ProviderId, ProviderId.Value, StringComparison.Ordinal) &&
            AntigravityManualCliComposition.IsManual(configuration.ProviderSettings)
            ? QuotaRefreshCapability.ExplicitManual
            : QuotaRefreshCapability.Automatic;
    }

    public Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return IsManual(request.ProviderSettings)
            ? Task.FromResult(_manual.Enroll(request))
            : AntigravityPassiveComposition.EnrollAsync(request, cancellationToken);
    }

    public Task<bool> CreateLocalStateAsync(
        IReadOnlyDictionary<string, string> providerSettings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(providerSettings);
        return IsManual(providerSettings)
            ? Task.FromResult(true)
            : _passive.CreateLocalStateAsync(providerSettings, cancellationToken);
    }

    public IQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        IQuotaBindingVerifier bindingVerifier)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(bindingVerifier);
        return IsManual(configuration.ProviderSettings)
            ? _manual.CreateProvider(configuration)
            : _passive.CreateProvider(configuration, bindingVerifier);
    }

    public Task<bool> RemoveLocalStateAsync(
        IReadOnlyDictionary<string, string> providerSettings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(providerSettings);
        return IsManual(providerSettings)
            ? Task.FromResult(true)
            : _passive.RemoveLocalStateAsync(providerSettings, cancellationToken);
    }

    private static bool IsManual(IReadOnlyDictionary<string, string> settings) =>
        AntigravityManualCliComposition.IsManual(settings);
}
