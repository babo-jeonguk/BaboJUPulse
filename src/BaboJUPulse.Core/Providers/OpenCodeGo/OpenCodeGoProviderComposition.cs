using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.OpenCodeGo;

/// <summary>
/// OpenCode Go-specific composition. It owns the consent gate, the transient key
/// enrollment path, the fixed request options, and adapter construction. Shared account
/// code never sees a key, digest, endpoint, or provider setting for this provider.
/// </summary>
public sealed class OpenCodeGoProviderComposition :
    IProviderSecretComposition,
    IUserSuppliedKeyEnrollment
{
    private readonly TimeProvider _timeProvider;
    private readonly Func<HttpMessageHandler>? _handlerFactory;

    public OpenCodeGoProviderComposition(
        TimeProvider timeProvider,
        Func<HttpMessageHandler>? handlerFactory = null)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
        _handlerFactory = handlerFactory;
    }

    public ProviderId ProviderId => OpenCodeGoProvider.ProviderId;

    public Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult(QuotaEnrollmentResult.Failed(
            new QuotaReadFailure(QuotaFailureKind.BindingUnavailable)));

    public async Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        ReadOnlyMemory<byte> providerSecret,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanEnroll(request, providerSecret))
        {
            return RejectedEnrollment();
        }

        using var provider = new OpenCodeGoProvider(
            new OpenCodeGoProviderOptions(),
            _timeProvider,
            bindingVerifier: null,
            EmptyProviderSecretReader.Instance,
            _handlerFactory?.Invoke());
        return await provider.EnrollAsync(providerSecret, cancellationToken).ConfigureAwait(false);
    }

    private static bool CanEnroll(
        AccountEnrollmentRequest request,
        ReadOnlyMemory<byte> providerSecret) =>
        request.ConsentGranted &&
        request.ProviderSettings.Count == 0 &&
        !providerSecret.IsEmpty &&
        providerSecret.Length <= ProviderSecret.MaximumSecretBytes;

    private static QuotaEnrollmentResult RejectedEnrollment() =>
        QuotaEnrollmentResult.Failed(new QuotaReadFailure(QuotaFailureKind.Unsupported));

    public IQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        IQuotaBindingVerifier bindingVerifier) =>
        CreateProvider(configuration, bindingVerifier, EmptyProviderSecretReader.Instance);

    public IQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        IQuotaBindingVerifier bindingVerifier,
        IProviderSecretReader providerSecretReader)
    {
        ArgumentNullException.ThrowIfNull(providerSecretReader);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(bindingVerifier);

        if (!string.Equals(configuration.ProviderId, ProviderId.Value, StringComparison.Ordinal) ||
            configuration.AuthorizationKind != QuotaAuthorizationKind.UserSuppliedKey ||
            configuration.ProviderSettings.Count != 0)
        {
            throw new ArgumentException(
                "The saved OpenCode Go configuration is invalid.",
                nameof(configuration));
        }

        return new OpenCodeGoProvider(
            new OpenCodeGoProviderOptions(),
            _timeProvider,
            bindingVerifier,
            providerSecretReader,
            _handlerFactory?.Invoke());
    }

    private sealed class EmptyProviderSecretReader : IProviderSecretReader
    {
        internal static EmptyProviderSecretReader Instance { get; } = new();

        public byte[]? Read() => null;
    }
}
