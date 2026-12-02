using System.Collections.ObjectModel;
using BaboJUPulse.Core.Accounts;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// Claude Code-specific composition. It owns the unverified local capture enrollment,
/// generation marker, snapshot reader, consent gate, and cleanup capability. Shared
/// account code sees only the provider composition contract.
/// </summary>
public sealed class ClaudeCodeProviderComposition :
    IProviderLocalStateEnrollment,
    IProviderLocalStateCleanup
{
    public const string CaptureGenerationKey = "captureGeneration";
    public const string CaptureContextKey = "captureContext";

    private readonly TimeProvider _timeProvider;
    private readonly ClaudeCodeCaptureStore _store;

    public ClaudeCodeProviderComposition(TimeProvider timeProvider, string? captureRootDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
        _store = new ClaudeCodeCaptureStore(
            captureRootDirectory ?? ClaudeCodeCapturePaths.CreateDefaultRoot(),
            timeProvider);
    }

    public ProviderId ProviderId => ClaudeCodeQuotaProvider.ClaudeCodeProviderId;

    public Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        if (!request.ConsentGranted || request.ProviderSettings.Count != 0)
        {
            return Task.FromResult(Rejected());
        }

        var generation = Guid.NewGuid();
        var contextMarker = Guid.NewGuid();
        return Task.FromResult(CreateResult(generation, contextMarker));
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

    private QuotaEnrollmentResult CreateResult(Guid generation, Guid contextMarker) =>
        QuotaEnrollmentResult.Success(new QuotaEnrollment(
            ProviderId,
            QuotaAuthorizationKind.LocalCapture,
            new QuotaSource("Claude Code status line", interfaceVersion: null, QuotaDeliveryMode.Passive),
            CreateBindingMaterial(generation, contextMarker),
            planLabel: null,
            CreateSettings(generation, contextMarker)));

    private static QuotaEnrollmentResult Rejected() =>
        QuotaEnrollmentResult.Failed(new QuotaReadFailure(QuotaFailureKind.Unsupported));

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
        if (TryReadSettings(providerSettings, out var generation, out _))
        {
            return Task.FromResult(_store.Remove(generation, cancellationToken));
        }

        // Without a usable generation no owned target can be named. Claim success only
        // when no app-owned generation directory exists at all; another account's state
        // makes the result explicitly incomplete instead of being scanned or deleted.
        return Task.FromResult(!_store.HasGenerationState());
    }

    private static QuotaBindingMaterial CreateBindingMaterial(Guid generation, Guid contextMarker) =>
        QuotaBindingMaterial.FromStableParts(
            "claude-code.local-capture",
            generation.ToString("D"),
            contextMarker.ToString("D"));

    private static ReadOnlyDictionary<string, string> CreateSettings(
        Guid generation,
        Guid contextMarker) =>
        new(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [CaptureGenerationKey] = generation.ToString("D"),
            [CaptureContextKey] = contextMarker.ToString("D"),
        });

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
