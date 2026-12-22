using BaboJUPulse.Core.Accounts;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// Claude Code-specific composition. It owns the unverified local capture enrollment,
/// explicit configuration-directory declaration, generation marker, snapshot reader,
/// consent gate, and cleanup capability. Shared account code sees only the provider
/// composition contract. A configuration directory is a user-declared local routing and
/// collision boundary; it is not a verified subscription identity. Enrollment and refresh
/// do not read its contents; the setup view checks only `statusLine` in its settings file
/// while setup is open.
/// </summary>
public sealed class ClaudeCodeProviderComposition :
    IProviderLocalStateEnrollment,
    IProviderLocalStateCleanup,
    IProviderEnrollmentContextValidator,
    IProviderActivationContextValidator
{
    public const string CaptureGenerationKey = "captureGeneration";
    public const string CaptureContextKey = "captureContext";
    public const string ConfigDirectoryKey = ClaudeCodeConfigDirectory.SettingKey;

    private static readonly ProviderId ClaudeCodeProviderId = ClaudeCodeQuotaProvider.ClaudeCodeProviderId;

    private readonly ClaudeCodeCaptureStore _store;

    public ClaudeCodeProviderComposition(TimeProvider timeProvider, string? captureRootDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _store = new ClaudeCodeCaptureStore(
            captureRootDirectory ?? ClaudeCodeCapturePaths.CreateDefaultRoot(),
            timeProvider);
    }

    public ProviderId ProviderId => ClaudeCodeProviderId;

    public Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        if (!request.ConsentGranted)
        {
            return Task.FromResult(Rejected(new QuotaReadFailure(QuotaFailureKind.Unsupported)));
        }

        if (!ClaudeCodeContextPolicy.TryResolveEnrollmentDirectory(
            request.ProviderSettings,
            out var configDirectory,
            out var contextFailure))
        {
            return Task.FromResult(Rejected(contextFailure));
        }

        var generation = Guid.NewGuid();
        var contextMarker = Guid.NewGuid();
        return Task.FromResult(CreateResult(generation, contextMarker, configDirectory));
    }

    public Task<bool> CreateLocalStateAsync(
        IReadOnlyDictionary<string, string> providerSettings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(providerSettings);
        if (!TryReadSettings(providerSettings, out var generation, out var contextMarker))
        {
            return Task.FromResult(false);
        }

        return Task.FromResult(
            _store.CreateEnrollment(generation, contextMarker, cancellationToken));
    }

    public IQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        IQuotaBindingVerifier bindingVerifier)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(bindingVerifier);

        if (!string.Equals(configuration.ProviderId, ProviderId.Value, StringComparison.Ordinal) ||
            configuration.AuthorizationKind != QuotaAuthorizationKind.LocalCapture ||
            !TryReadSettings(configuration.ProviderSettings, out var generation, out var contextMarker))
        {
            throw new ArgumentException(
                "The saved Claude Code capture configuration is invalid.",
                nameof(configuration));
        }

        return new ClaudeCodeQuotaProvider(
            _store,
            generation,
            contextMarker,
            bindingVerifier);
    }

    public Task<bool> RemoveLocalStateAsync(
        IReadOnlyDictionary<string, string> providerSettings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(providerSettings);
        return Task.FromResult(
            TryReadSettings(providerSettings, out var generation, out var contextMarker) &&
            _store.Remove(generation, contextMarker, cancellationToken));
    }

    public QuotaReadFailure? ValidateEnrollmentContext(
        AccountEnrollmentRequest request,
        IReadOnlyList<AccountConfiguration> existingAccounts,
        QuotaAccountId? rebindAccountId) =>
        ClaudeCodeContextPolicy.ValidateEnrollment(request, existingAccounts, rebindAccountId);

    /// <summary>
    /// Rechecks a persisted Account before restart activation. A legacy record with no
    /// declared directory remains valid only while it is the sole Claude Code Account. A
    /// missing or colliding directory is an Account-local failure; it never erases the
    /// record or the capture generation, so removal and retry remain possible.
    /// </summary>
    public QuotaReadFailure? ValidateActivationContext(
        AccountConfiguration configuration,
        IReadOnlyList<AccountConfiguration> accounts) =>
        ClaudeCodeContextPolicy.ValidateActivation(configuration, accounts);

    private QuotaEnrollmentResult CreateResult(
        Guid generation,
        Guid contextMarker,
        string configDirectory) =>
        QuotaEnrollmentResult.Success(new QuotaEnrollment(
            ProviderId,
            QuotaAuthorizationKind.LocalCapture,
            new QuotaSource("Claude Code status line", interfaceVersion: null, QuotaDeliveryMode.Passive),
            CreateBindingMaterial(generation, contextMarker),
            planLabel: null,
            CreateSettings(generation, contextMarker, configDirectory)));

    private static QuotaEnrollmentResult Rejected(QuotaReadFailure failure) =>
        QuotaEnrollmentResult.Failed(failure);

    private static QuotaBindingMaterial CreateBindingMaterial(Guid generation, Guid contextMarker) =>
        QuotaBindingMaterial.FromStableParts(
            "claude-code.local-capture",
            generation.ToString("D"),
            contextMarker.ToString("D"));

    private static Dictionary<string, string> CreateSettings(
        Guid generation,
        Guid contextMarker,
        string configDirectory) =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [CaptureGenerationKey] = generation.ToString("D"),
            [CaptureContextKey] = contextMarker.ToString("D"),
            [ConfigDirectoryKey] = configDirectory,
        };

    private static bool TryReadSettings(
        IReadOnlyDictionary<string, string> settings,
        out Guid generation,
        out Guid contextMarker)
    {
        generation = Guid.Empty;
        contextMarker = Guid.Empty;
        return settings.TryGetValue(CaptureGenerationKey, out var generationText) &&
            Guid.TryParseExact(generationText, "D", out generation) &&
            settings.TryGetValue(CaptureContextKey, out var contextText) &&
            Guid.TryParseExact(contextText, "D", out contextMarker);
    }
}
