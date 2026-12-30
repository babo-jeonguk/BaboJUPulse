using BaboJUPulse.Core.Providers.Shared.PassiveCapture;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.ClaudeCode;

public sealed class ClaudeCodeProviderComposition :
    IProviderLocalStateCleanup,
    IProviderEnrollmentContextValidator,
    IProviderActivationContextValidator
{
    public const string CaptureGenerationKey = "captureGeneration";
    public const string CaptureContextKey = "captureContext";
    public const string ConfigDirectoryKey = ClaudeCodeConfigDirectory.SettingKey;

    private readonly TimeProvider _timeProvider;
    private readonly Func<string?> _findExecutable;
    private readonly string? _captureRootDirectory;

    public ClaudeCodeProviderComposition(TimeProvider timeProvider)
        : this(timeProvider, ClaudeCodeExecutable.Find, captureRootDirectory: null)
    {
    }

    internal ClaudeCodeProviderComposition(
        TimeProvider timeProvider,
        Func<string?> findExecutable,
        string? captureRootDirectory)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(findExecutable);
        _timeProvider = timeProvider;
        _findExecutable = findExecutable;
        _captureRootDirectory = captureRootDirectory;
    }

    public ProviderId ProviderId => ClaudeCodeQuotaProvider.ClaudeCodeProviderId;

    public async Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.ConsentGranted)
        {
            return Failed(QuotaFailureKind.Unsupported);
        }

        if (!ClaudeCodeConfigDirectory.TryReadStoredDirectory(
            request.ProviderSettings,
            out var configDirectory))
        {
            return Failed(QuotaFailureKind.ContextRequired);
        }

        var provider = new ClaudeCodeQuotaProvider(configDirectory, _timeProvider, _findExecutable);
        return await provider.EnrollAsync(cancellationToken).ConfigureAwait(false);
    }

    public IQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        IQuotaBindingVerifier bindingVerifier)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(bindingVerifier);

        if (!ClaudeCodeContextPolicy.IsDirectRead(configuration) ||
            !ClaudeCodeConfigDirectory.TryReadStoredDirectory(
                configuration.ProviderSettings,
                out var configDirectory))
        {
            throw new ArgumentException(
                "The saved Claude Code configuration is invalid.",
                nameof(configuration));
        }

        return new ClaudeCodeQuotaProvider(
            configDirectory,
            _timeProvider,
            _findExecutable,
            bindingVerifier);
    }

    public Task<bool> RemoveLocalStateAsync(
        IReadOnlyDictionary<string, string> providerSettings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(providerSettings);
        var hasGeneration = providerSettings.TryGetValue(CaptureGenerationKey, out var generationText);
        var hasContext = providerSettings.TryGetValue(CaptureContextKey, out var contextText);
        if (!hasGeneration && !hasContext)
        {
            return Task.FromResult(true);
        }

        return Task.FromResult(
            Guid.TryParseExact(generationText, "D", out var generation) &&
            Guid.TryParseExact(contextText, "D", out var contextMarker) &&
            PassiveCaptureCleanup.Remove(
                PassiveCapturePaths.Create(
                    _captureRootDirectory ?? PassiveCapturePaths.CreateDefaultRoot(PassiveCaptureLayout.ClaudeCode),
                    generation,
                    PassiveCaptureLayout.ClaudeCode),
                contextMarker,
                static _ => true,
                cancellationToken));
    }

    public QuotaReadFailure? ValidateEnrollmentContext(
        AccountEnrollmentRequest request,
        IReadOnlyList<AccountConfiguration> existingAccounts,
        QuotaAccountId? rebindAccountId) =>
        ClaudeCodeContextPolicy.ValidateEnrollment(request, existingAccounts, rebindAccountId);

    public QuotaReadFailure? ValidateActivationContext(
        AccountConfiguration configuration,
        IReadOnlyList<AccountConfiguration> accounts) =>
        ClaudeCodeContextPolicy.ValidateActivation(configuration, accounts);

    private static QuotaEnrollmentResult Failed(QuotaFailureKind kind) =>
        QuotaEnrollmentResult.Failed(new QuotaReadFailure(kind));
}
