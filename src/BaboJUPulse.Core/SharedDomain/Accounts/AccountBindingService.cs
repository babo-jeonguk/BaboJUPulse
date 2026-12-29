using System.ComponentModel;
using System.IO;
using System.Security.Cryptography;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

public sealed class BindingSecret
{
    internal BindingSecret(Guid keyId, byte[] key, string fingerprint, string target)
    {
        KeyId = keyId;
        KeyData = key;
        Fingerprint = fingerprint;
        Target = target;
    }

    public Guid KeyId { get; }

    public ReadOnlyMemory<byte> Key => KeyData;

    internal byte[] KeyData { get; }

    public string Fingerprint { get; }

    public string Target { get; }
}

/// <summary>
/// Creates, persists, and removes one account's local binding material. Only the keyed
/// fingerprint and opaque key identifier reach configuration; the secret key goes to
/// the injected protected key store.
/// </summary>
public sealed class AccountBindingService
{
    private const int BindingKeyBytes = 32;

    private readonly IAccountKeyStore _keyStore;
    private readonly TimeProvider _timeProvider;

    public AccountBindingService(IAccountKeyStore keyStore, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(keyStore);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _keyStore = keyStore;
        _timeProvider = timeProvider;
    }

    public IAccountKeyStore KeyStore => _keyStore;

    public DateTimeOffset GetUtcNow() => _timeProvider.GetUtcNow();

    public static BindingSecret CreateSecret(
        ProviderId providerId,
        QuotaAccountId accountId,
        QuotaBindingMaterial material)
    {
        var keyId = Guid.NewGuid();
        var key = RandomNumberGenerator.GetBytes(BindingKeyBytes);
        return new BindingSecret(
            keyId,
            key,
            QuotaBindingFingerprint.Create(key, material),
            AccountKeyTarget.Create(providerId.Value, accountId.Value, keyId));
    }

    public static ProviderSecret CreateProviderSecret(
        ProviderId providerId,
        QuotaAccountId accountId,
        ReadOnlySpan<byte> value)
    {
        if (value.IsEmpty || value.Length > ProviderSecret.MaximumSecretBytes)
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                "The provider secret length is outside the supported range.");
        }

        var secretId = Guid.NewGuid();
        return new ProviderSecret(
            secretId,
            value.ToArray(),
            AccountKeyTarget.CreateProviderSecret(providerId.Value, accountId.Value, secretId));
    }

    public AccountConfiguration CreateConfiguration(
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        QuotaAccountId accountId,
        BindingSecret secret,
        Guid? providerSecretKeyId = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(secret);

        return new AccountConfiguration
        {
            AccountId = accountId.Value,
            ProviderId = enrollment.ProviderId.Value,
            Alias = request.Alias,
            Enabled = true,
            ProviderSettings = new Dictionary<string, string>(
                enrollment.ProviderSettings,
                StringComparer.Ordinal),
            BindingKeyId = secret.KeyId,
            BindingFingerprint = secret.Fingerprint,
            ProviderSecretKeyId = providerSecretKeyId,
            AuthorizationKind = enrollment.AuthorizationKind,
            LastVerifiedAt = _timeProvider.GetUtcNow(),
        };
    }

    public byte[]? ReadKey(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return _keyStore.Read(AccountKeyTarget.Create(
            configuration.ProviderId,
            configuration.AccountId,
            configuration.BindingKeyId));
    }

    public static bool IsValidKey(ReadOnlySpan<byte> key) =>
        key.Length >= QuotaBindingFingerprint.MinimumKeyBytes &&
        key.Length <= QuotaBindingFingerprint.MaximumKeyBytes;

    public void WriteKey(BindingSecret secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        _keyStore.Write(secret.Target, secret.Key.Span);
    }

    public void WriteProviderSecret(ProviderSecret secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        _keyStore.Write(secret.Target, secret.Value.Span);
    }

    public byte[]? ReadProviderSecret(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (configuration.ProviderSecretKeyId is not { } secretId ||
            secretId == Guid.Empty)
        {
            return null;
        }

        return _keyStore.Read(AccountKeyTarget.CreateProviderSecret(
            configuration.ProviderId,
            configuration.AccountId,
            secretId));
    }

    public static async Task<AccountStoreResult> TryAddAsync(
        LocalAccountStore store,
        AccountConfiguration configuration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(configuration);
        return await TryStoreAsync(
            () => store.AddAsync(configuration, cancellationToken)).ConfigureAwait(false);
    }

    internal static async Task<AccountStoreResult> TryAddAsync(
        LocalAccountStore store,
        AccountConfiguration configuration,
        AccountStoreDurableValidator? durableValidator,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(configuration);
        return await TryStoreAsync(
            () => durableValidator is null
                ? store.AddAsync(configuration, cancellationToken)
                : store.AddAsync(configuration, durableValidator, cancellationToken))
            .ConfigureAwait(false);
    }

    public static async Task<AccountStoreResult> TryUpdateAsync(
        LocalAccountStore store,
        AccountConfiguration configuration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(configuration);
        return await TryStoreAsync(
            () => store.UpdateAsync(configuration, cancellationToken)).ConfigureAwait(false);
    }

    public static async Task<AccountStoreResult> TryUpdateAsync(
        LocalAccountStore store,
        AccountConfiguration expected,
        AccountConfiguration configuration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(configuration);
        return await TryStoreAsync(
            () => store.UpdateAsync(expected, configuration, cancellationToken)).ConfigureAwait(false);
    }

    internal static async Task<AccountStoreResult> TryUpdateAsync(
        LocalAccountStore store,
        AccountConfiguration expected,
        AccountConfiguration configuration,
        AccountStoreDurableValidator? durableValidator,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(configuration);
        return await TryStoreAsync(
            () => durableValidator is null
                ? store.UpdateAsync(expected, configuration, cancellationToken)
                : store.UpdateAsync(expected, configuration, durableValidator, cancellationToken))
            .ConfigureAwait(false);
    }

    public static async Task<AccountStoreResult> TryRemoveAsync(
        LocalAccountStore store,
        Guid accountId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        return await TryStoreAsync(
            () => store.RemoveAsync(accountId, cancellationToken)).ConfigureAwait(false);
    }

    public static async Task<AccountStoreResult> TryRemoveAsync(
        LocalAccountStore store,
        AccountConfiguration expected,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(expected);
        return await TryStoreAsync(
            () => store.RemoveAsync(expected, cancellationToken)).ConfigureAwait(false);
    }

    private static async Task<AccountStoreResult> TryStoreAsync(
        Func<Task<AccountStoreResult>> operation)
    {
        try
        {
            return await operation().ConfigureAwait(false);
        }
        catch (Exception exception) when (IsExpectedLocalFailure(exception))
        {
            return AccountStoreResult.StorageFailure;
        }
    }

    public static bool IsExpectedLocalFailure(Exception exception) =>
        exception is IOException or
        UnauthorizedAccessException or
        Win32Exception or
        ArgumentException;
}
