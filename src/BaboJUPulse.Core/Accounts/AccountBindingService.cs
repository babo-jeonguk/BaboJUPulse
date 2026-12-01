using System.ComponentModel;
using System.IO;
using System.Security.Cryptography;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;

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

    public AccountConfiguration CreateConfiguration(
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        QuotaAccountId accountId,
        BindingSecret secret)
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

    public void DeleteKey(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        DeleteTarget(AccountKeyTarget.Create(
            configuration.ProviderId,
            configuration.AccountId,
            configuration.BindingKeyId));
    }

    public void DeleteTarget(string target) => _keyStore.Delete(target);

    public static async Task<bool> TrySaveAsync(
        LocalAccountStore store,
        AccountConfiguration? configuration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        try
        {
            await store.SaveAsync(configuration, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception exception) when (IsExpectedLocalFailure(exception))
        {
            return false;
        }
    }

    public static bool IsExpectedLocalFailure(Exception exception) =>
        exception is IOException or
        UnauthorizedAccessException or
        Win32Exception or
        ArgumentException;

    public static void DeleteTargetQuietly(IAccountKeyStore keyStore, string target)
    {
        ArgumentNullException.ThrowIfNull(keyStore);
        try
        {
            keyStore.Delete(target);
        }
        catch (Exception exception) when (IsExpectedLocalFailure(exception))
        {
        }
    }
}
