using System.Collections.ObjectModel;
using BaboJUPulse.Core.Providers.Shared.PassiveCapture;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.Antigravity;

/// <summary>
/// The legacy passive Antigravity composition. It owns the intended-email confirmation,
/// unverified local capture enrollment, generation marker, keyed comparison material,
/// snapshot reader, and cleanup capability. New enrollment does not select this mode.
/// </summary>
internal sealed class AntigravityPassiveComposition
{
    private const string BindingDomain = "antigravity.local-capture";

    private readonly AntigravityCaptureStore _store;

    internal AntigravityPassiveComposition(
        TimeProvider timeProvider,
        string? captureRootDirectory)
    {
        _store = new AntigravityCaptureStore(
            captureRootDirectory ?? PassiveCapturePaths.CreateDefaultRoot(PassiveCaptureLayout.Antigravity),
            timeProvider);
    }

    internal static ProviderId ProviderId => AntigravityQuotaProvider.AntigravityProviderId;

    internal static Task<QuotaEnrollmentResult> EnrollAsync(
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

    internal Task<bool> CreateLocalStateAsync(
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

    internal IQuotaProvider CreateProvider(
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

    internal Task<bool> RemoveLocalStateAsync(
        IReadOnlyDictionary<string, string> providerSettings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(providerSettings);
        return Task.FromResult(
            TryReadGenerationAndContext(providerSettings, out var generation, out var contextMarker) &&
            _store.Remove(generation, contextMarker, cancellationToken));
    }

    private static QuotaEnrollmentResult CreateResult(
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
            [AntigravityProviderComposition.CaptureGenerationKey] = generation.ToString("D"),
            [AntigravityProviderComposition.CaptureContextKey] = contextMarker.ToString("D"),
            [AntigravityProviderComposition.IdentitySaltKey] = AntigravityIdentityMarker.EncodeSalt(identitySalt),
            [AntigravityProviderComposition.IdentityMarkerKey] = identityMarker,
        });

    private static bool TryReadGenerationAndContext(
        IReadOnlyDictionary<string, string> settings,
        out Guid generation,
        out Guid contextMarker)
    {
        generation = Guid.Empty;
        contextMarker = Guid.Empty;
        return settings.TryGetValue(AntigravityProviderComposition.CaptureGenerationKey, out var generationText) &&
            Guid.TryParseExact(generationText, "D", out generation) &&
            settings.TryGetValue(AntigravityProviderComposition.CaptureContextKey, out var contextText) &&
            Guid.TryParseExact(contextText, "D", out contextMarker);
    }

    private static bool TryReadIntendedEmail(
        IReadOnlyDictionary<string, string> settings,
        out string email)
    {
        email = string.Empty;
        return settings.Count == 1 &&
            settings.TryGetValue(AntigravityProviderComposition.IntendedEmailKey, out var value) &&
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
        if (!settings.TryGetValue(AntigravityProviderComposition.CaptureGenerationKey, out var generationText) ||
            !Guid.TryParseExact(generationText, "D", out generation) ||
            !settings.TryGetValue(AntigravityProviderComposition.CaptureContextKey, out var contextText) ||
            !Guid.TryParseExact(contextText, "D", out contextMarker) ||
            !settings.TryGetValue(AntigravityProviderComposition.IdentitySaltKey, out var saltText) ||
            !AntigravityIdentityMarker.TryDecodeSalt(saltText, out identitySalt) ||
            !settings.TryGetValue(AntigravityProviderComposition.IdentityMarkerKey, out var markerText) ||
            !AntigravityIdentityMarker.IsValidMarker(markerText))
        {
            return false;
        }

        identityMarker = markerText;
        return true;
    }
}
