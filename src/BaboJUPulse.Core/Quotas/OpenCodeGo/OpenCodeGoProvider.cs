using System.Security.Cryptography;
using BaboJUPulse.Core.Accounts;

namespace BaboJUPulse.Core.Quotas.OpenCodeGo;

/// <summary>
/// Deep OpenCode Go adapter behind the shared quota port. It owns key-derived binding
/// material, the fail-closed binding check before any request, and mapping into the
/// shared quota model. The fixed HTTPS destination, bearer header, request bounds,
/// response parsing, and endpoint-specific failures stay behind its transport.
/// </summary>
public sealed class OpenCodeGoProvider : IQuotaProvider, IDisposable
{
    private const int MinimumKeyBytes = 1;

    private readonly TimeProvider _timeProvider;
    private readonly IQuotaBindingVerifier? _bindingVerifier;
    private readonly OpenCodeGoHttpTransport _transport;
    private readonly byte[] _providerSecret;
    private bool _disposed;

    public OpenCodeGoProvider(
        OpenCodeGoProviderOptions options,
        TimeProvider timeProvider,
        IQuotaBindingVerifier? bindingVerifier = null,
        ReadOnlyMemory<byte> providerSecret = default,
        HttpMessageHandler? handler = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);

        if (providerSecret.Length > ProviderSecret.MaximumSecretBytes)
        {
            throw new ArgumentOutOfRangeException(
                nameof(providerSecret),
                "The provider secret length is outside the supported range.");
        }

        _timeProvider = timeProvider;
        _bindingVerifier = bindingVerifier;
        _providerSecret = providerSecret.IsEmpty ? [] : providerSecret.ToArray();
        _transport = new OpenCodeGoHttpTransport(options, timeProvider, handler);
    }

    public static ProviderId ProviderId { get; } = new("opencode-go");

    ProviderId IQuotaProvider.ProviderId => ProviderId;

    public async Task<QuotaReadResult> ReadQuotaAsync(
        QuotaAccount account,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);

        if (ValidateRead(account) is { } failure)
        {
            return QuotaReadResult.Failed(failure);
        }

        var fetch = await _transport.FetchAsync(_providerSecret, cancellationToken).ConfigureAwait(false);
        return fetch.Failure is { } fetchFailure
            ? QuotaReadResult.Failed(fetchFailure)
            : QuotaReadResult.Success(CreateObservation(account, fetch.Windows));
    }

    private QuotaReadFailure? ValidateRead(QuotaAccount account)
    {
        if (account.ProviderId != ProviderId ||
            account.AuthorizationKind != QuotaAuthorizationKind.UserSuppliedKey)
        {
            return new QuotaReadFailure(QuotaFailureKind.Unsupported);
        }

        if (_bindingVerifier is null || _providerSecret.Length < MinimumKeyBytes)
        {
            return new QuotaReadFailure(QuotaFailureKind.BindingUnavailable);
        }

        return _bindingVerifier.Matches(OpenCodeGoKeyBinding.CreateMaterial(_providerSecret))
            ? null
            : new QuotaReadFailure(QuotaFailureKind.AccountMismatch);
    }

    public async Task<QuotaEnrollmentResult> EnrollAsync(CancellationToken cancellationToken)
    {
        if (_providerSecret.Length < MinimumKeyBytes)
        {
            return QuotaEnrollmentResult.Failed(
                new QuotaReadFailure(QuotaFailureKind.BindingUnavailable));
        }

        var fetch = await _transport.FetchAsync(_providerSecret, cancellationToken).ConfigureAwait(false);
        if (fetch.Failure is { } failure)
        {
            return QuotaEnrollmentResult.Failed(failure);
        }

        return QuotaEnrollmentResult.Success(new QuotaEnrollment(
            ProviderId,
            QuotaAuthorizationKind.UserSuppliedKey,
            CreateSource(),
            OpenCodeGoKeyBinding.CreateMaterial(_providerSecret),
            planLabel: null));
    }

    private QuotaObservation CreateObservation(
        QuotaAccount account,
        IReadOnlyList<QuotaWindow> windows)
    {
        var acquiredAt = _timeProvider.GetUtcNow();
        return new QuotaObservation(
            account,
            CreateSource(),
            acquiredAt,
            acquiredAt,
            windows,
            bankedResets: null,
            planLabel: null);
    }

    private static QuotaSource CreateSource() =>
        new("OpenCode Go usage", interfaceVersion: null, QuotaDeliveryMode.OnDemand);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CryptographicOperations.ZeroMemory(_providerSecret);
        _transport.Dispose();
    }
}
