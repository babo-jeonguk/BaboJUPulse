using System.Collections.ObjectModel;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas.PassiveCapture;

namespace BaboJUPulse.Core.Quotas.Antigravity;

/// <summary>
/// Antigravity-specific composition. It owns the explicit intended-email confirmation,
/// unverified local capture enrollment, generation marker, keyed comparison material,
/// snapshot reader, consent gate, and cleanup capability. Shared account code sees only
/// the provider composition contract.
/// </summary>
public sealed class AntigravityProviderComposition :
    IProviderLocalStateEnrollment,
    IProviderLocalStateCleanup
{
    public const string CaptureGenerationKey = "captureGeneration";
    public const string CaptureContextKey = "captureContext";
    public const string IdentitySaltKey = "identitySalt";
    public const string IdentityMarkerKey = "identityMarker";
    public const string IntendedEmailKey = "intendedEmail";

    private const string BindingDomain = "antigravity.local-capture";

    private readonly AntigravityCaptureStore _store;

    public AntigravityProviderComposition(
        TimeProvider timeProvider,
        string? captureRootDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _store = new AntigravityCaptureStore(
            captureRootDirectory ?? PassiveCapturePaths.CreateDefaultRoot(PassiveCaptureLayout.Antigravity),
            timeProvider);
    }

    public ProviderId ProviderId => AntigravityQuotaProvider.AntigravityProviderId;

    /// <summary>
    /// Validates and normalizes the intended account email for local comparison. The
    /// value is transient UI input and is never persisted.
    /// </summary>
    public static bool TryNormalizeIntendedEmail(string? value, out string normalized) =>
        AntigravityIdentityMarker.TryNormalizeEmail(value, out normalized);

    public Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        if (!request.ConsentGranted ||
            !TryReadIntendedEmail(request.ProviderSettings, out var email))
        {
            return Task.FromResult(Rejected());
        }

        var generation = Guid.NewGuid();
        var contextMarker = Guid.NewGuid();
        var identitySalt = AntigravityIdentityMarker.CreateSalt();
        var identityMarker = AntigravityIdentityMarker.Create(
            generation,
            contextMarker,
            identitySalt,
            email);
        return Task.FromResult(CreateResult(
            generation,
            contextMarker,
            identitySalt,
            identityMarker));
    }

    public Task<bool> CreateLocalStateAsync(
        IReadOnlyDictionary<string, string> providerSettings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(providerSettings);
        if (!TryReadSettings(
                providerSettings,
                out var generation,
                out var contextMarker,
                out var identitySalt,
                out var identityMarker))
        {
            return Task.FromResult(false);
        }

        return Task.FromResult(_store.CreateEnrollment(
            generation,
            contextMarker,
            identitySalt,
            identityMarker,
            cancellationToken));
    }

    public IQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        IQuotaBindingVerifier bindingVerifier)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(bindingVerifier);

        if (!string.Equals(configuration.ProviderId, ProviderId.Value, StringComparison.Ordinal) ||
            configuration.AuthorizationKind != QuotaAuthorizationKind.LocalCapture ||
            !TryReadSettings(
                configuration.ProviderSettings,
                out var generation,
                out var contextMarker,
                out _,
                out var identityMarker))
        {
            throw new ArgumentException(
                "The saved Antigravity capture configuration is invalid.",
                nameof(configuration));
        }

        return new AntigravityQuotaProvider(
            _store,
            generation,
            contextMarker,
            identityMarker,
            bindingVerifier);
    }

    public Task<bool> RemoveLocalStateAsync(
        IReadOnlyDictionary<string, string> providerSettings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(providerSettings);
        if (TryReadGeneration(providerSettings, out var generation))
        {
            return Task.FromResult(_store.Remove(generation, cancellationToken));
        }

        // Without a usable generation no owned target can be named. Claim success only
        // when no app-owned generation directory exists at all; another account's state
        // makes the result explicitly incomplete rather than being scanned or deleted.
        return Task.FromResult(!_store.HasGenerationState());
    }

    private QuotaEnrollmentResult CreateResult(
        Guid generation,
        Guid contextMarker,
        ReadOnlySpan<byte> identitySalt,
        string identityMarker) =>
        QuotaEnrollmentResult.Success(new QuotaEnrollment(
            ProviderId,
            QuotaAuthorizationKind.LocalCapture,
            new QuotaSource("Antigravity status line", interfaceVersion: null, QuotaDeliveryMode.Passive),
            CreateBindingMaterial(generation, contextMarker),
            planLabel: null,
            CreateSettings(generation, contextMarker, identitySalt, identityMarker)));

    private static QuotaEnrollmentResult Rejected() =>
        QuotaEnrollmentResult.Failed(new QuotaReadFailure(QuotaFailureKind.Unsupported));

    private static QuotaBindingMaterial CreateBindingMaterial(
        Guid generation,
        Guid contextMarker) =>
        QuotaBindingMaterial.FromStableParts(
            BindingDomain,
            generation.ToString("D"),
            contextMarker.ToString("D"));

    private static ReadOnlyDictionary<string, string> CreateSettings(
        Guid generation,
        Guid contextMarker,
        ReadOnlySpan<byte> identitySalt,
        string identityMarker) =>
        new(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [CaptureGenerationKey] = generation.ToString("D"),
            [CaptureContextKey] = contextMarker.ToString("D"),
            [IdentitySaltKey] = AntigravityIdentityMarker.EncodeSalt(identitySalt),
            [IdentityMarkerKey] = identityMarker,
        });

    private static bool TryReadGeneration(
        IReadOnlyDictionary<string, string> settings,
        out Guid generation)
    {
        generation = Guid.Empty;
        return settings.TryGetValue(CaptureGenerationKey, out var generationText) &&
            Guid.TryParseExact(generationText, "D", out generation);
    }

    private static bool TryReadIntendedEmail(
        IReadOnlyDictionary<string, string> settings,
        out string email)
    {
        email = string.Empty;
        return settings.Count == 1 &&
            settings.TryGetValue(IntendedEmailKey, out var value) &&
            AntigravityIdentityMarker.TryNormalizeEmail(value, out email);
    }

    private static bool TryReadSettings(
        IReadOnlyDictionary<string, string> settings,
        out Guid generation,
        out Guid contextMarker,
        out byte[] identitySalt,
        out string identityMarker)
    {
        generation = Guid.Empty;
        contextMarker = Guid.Empty;
        identitySalt = [];
        identityMarker = string.Empty;
        if (!settings.TryGetValue(CaptureGenerationKey, out var generationText) ||
            !Guid.TryParseExact(generationText, "D", out generation) ||
            !settings.TryGetValue(CaptureContextKey, out var contextText) ||
            !Guid.TryParseExact(contextText, "D", out contextMarker) ||
            !settings.TryGetValue(IdentitySaltKey, out var saltText) ||
            !AntigravityIdentityMarker.TryDecodeSalt(saltText, out identitySalt) ||
            !settings.TryGetValue(IdentityMarkerKey, out var markerText) ||
            !AntigravityIdentityMarker.IsValidMarker(markerText))
        {
            return false;
        }

        identityMarker = markerText;
        return true;
    }
}
