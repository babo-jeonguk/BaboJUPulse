using System.Security.Cryptography;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.OpenCodeGo;

/// <summary>
/// Deep OpenCode Go adapter behind the shared quota port. It owns key-derived binding
/// material, the fail-closed binding check before any request, and mapping into the
/// shared quota model. The protected key is read per request through a narrow credential
/// seam and zeroed after use; it is not retained for the activation lifetime.
/// </summary>
public sealed class OpenCodeGoProvider : IQuotaProvider, IDisposable
{
    private const int MinimumKeyBytes = 1;

    private readonly TimeProvider _timeProvider;
    private readonly IQuotaBindingVerifier? _bindingVerifier;
    private readonly IProviderSecretReader _providerSecretReader;
    private readonly OpenCodeGoHttpTransport _transport;
    private bool _disposed;

    public OpenCodeGoProvider(
        OpenCodeGoProviderOptions options,
        TimeProvider timeProvider,
        IQuotaBindingVerifier? bindingVerifier,
        IProviderSecretReader providerSecretReader,
        HttpMessageHandler? handler = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(providerSecretReader);

        _timeProvider = timeProvider;
        _bindingVerifier = bindingVerifier;
        _providerSecretReader = providerSecretReader;
        _transport = new OpenCodeGoHttpTransport(options, timeProvider, handler);
    }

    public static ProviderId ProviderId { get; } = new("opencode-go");

    ProviderId IQuotaProvider.ProviderId => ProviderId;

    public async Task<QuotaReadResult> ReadQuotaAsync(
        QuotaAccount account,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);

        if (!IsSupportedRead(account))
        {
            return UnsupportedResult();
        }

        var providerSecret = ReadProviderSecret();
        if (providerSecret is null)
        {
            return BindingUnavailableResult();
        }

        try
        {
            return await ReadWithSecretAsync(account, providerSecret, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(providerSecret);
        }
    }

    private async Task<QuotaReadResult> ReadWithSecretAsync(
        QuotaAccount account,
        byte[] providerSecret,
        CancellationToken cancellationToken)
    {
        if (ValidateRead(providerSecret) is { } failure)
        {
            return QuotaReadResult.Failed(failure);
        }

        var fetch = await _transport.FetchAsync(providerSecret, cancellationToken).ConfigureAwait(false);
        return fetch.Failure is { } fetchFailure
            ? QuotaReadResult.Failed(fetchFailure)
            : QuotaReadResult.Success(CreateObservation(account, fetch.Windows));
    }

    private byte[]? ReadProviderSecret()
    {
        try
        {
            return _providerSecretReader.Read();
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            return null;
        }
    }

    private static bool IsSupportedRead(QuotaAccount account) =>
        account.ProviderId == ProviderId &&
        account.AuthorizationKind == QuotaAuthorizationKind.UserSuppliedKey;

    private static QuotaReadResult UnsupportedResult() =>
        QuotaReadResult.Failed(new QuotaReadFailure(QuotaFailureKind.Unsupported));

    private static QuotaReadResult BindingUnavailableResult() =>
        QuotaReadResult.Failed(new QuotaReadFailure(QuotaFailureKind.BindingUnavailable));

    private QuotaReadFailure? ValidateRead(ReadOnlySpan<byte> providerSecret)
    {
        if (providerSecret.Length < MinimumKeyBytes ||
            providerSecret.Length > ProviderSecret.MaximumSecretBytes)
        {
            return new QuotaReadFailure(QuotaFailureKind.BindingUnavailable);
        }

        if (_bindingVerifier is null)
        {
            return new QuotaReadFailure(QuotaFailureKind.BindingUnavailable);
        }

        return _bindingVerifier.Matches(OpenCodeGoKeyBinding.CreateMaterial(providerSecret))
            ? null
            : new QuotaReadFailure(QuotaFailureKind.AccountMismatch);
    }

    public async Task<QuotaEnrollmentResult> EnrollAsync(
        ReadOnlyMemory<byte> providerSecret,
        CancellationToken cancellationToken)
    {
        if (providerSecret.Length < MinimumKeyBytes ||
            providerSecret.Length > ProviderSecret.MaximumSecretBytes)
        {
            return QuotaEnrollmentResult.Failed(
                new QuotaReadFailure(QuotaFailureKind.BindingUnavailable));
        }

        var fetch = await _transport.FetchAsync(providerSecret, cancellationToken).ConfigureAwait(false);
        if (fetch.Failure is { } failure)
        {
            return QuotaEnrollmentResult.Failed(failure);
        }

        return QuotaEnrollmentResult.Success(new QuotaEnrollment(
            ProviderId,
            QuotaAuthorizationKind.UserSuppliedKey,
            CreateSource(),
            OpenCodeGoKeyBinding.CreateMaterial(providerSecret.Span),
            planLabel: null));
    }

    private QuotaObservation CreateObservation(
        QuotaAccount account,
        IReadOnlyList<QuotaWindow> windows)
    {
        var acquiredAt = _timeProvider.GetUtcNow();
        return QuotaObservation.WithAcquisitionFallback(
            account,
            CreateSource(),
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
        _transport.Dispose();
    }
}
