using System.Security.Cryptography;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// Never part of the configuration, an enrollment request, a log, or UI state. Disposal zeroes the
/// buffer.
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
