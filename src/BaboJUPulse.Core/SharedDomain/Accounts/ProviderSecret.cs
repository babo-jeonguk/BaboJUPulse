using System.Security.Cryptography;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// Transient protected provider secret owned by one local account. It is written to the
/// protected key store during enrollment and is never part of configuration, an
/// enrollment DTO, logs, or UI state. Disposing it zeroes the mutable byte buffer.
/// </summary>
public sealed class ProviderSecret : IDisposable
{
    // Windows Credential Manager caps a generic credential blob at 5 * 512 bytes.
    public const int MaximumSecretBytes = 2560;

    private byte[] _value;
    private bool _disposed;

    internal ProviderSecret(Guid secretId, byte[] value, string target)
    {
        SecretId = secretId;
        _value = value;
        Target = target;
    }

    public Guid SecretId { get; }

    public string Target { get; }

    public ReadOnlyMemory<byte> Value
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _value;
        }
    }

    internal byte[] ValueData => _value;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CryptographicOperations.ZeroMemory(_value);
        _value = [];
    }
}
