namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>Disposal zeroes the copy of the key.</summary>
public sealed class HmacQuotaBindingVerifier : IQuotaBindingVerifier, IDisposable
{
    private readonly byte[] _key;
    private readonly string _expectedFingerprint;
    private bool _disposed;

    public HmacQuotaBindingVerifier(ReadOnlySpan<byte> key, string expectedFingerprint)
    {
        if (string.IsNullOrWhiteSpace(expectedFingerprint))
        {
            throw new ArgumentException("A binding fingerprint is required.", nameof(expectedFingerprint));
        }

        if (key.Length < QuotaBindingFingerprint.MinimumKeyBytes ||
            key.Length > QuotaBindingFingerprint.MaximumKeyBytes)
        {
            throw new ArgumentException("The binding key length is outside the supported range.", nameof(key));
        }

        _key = key.ToArray();
        _expectedFingerprint = expectedFingerprint;
    }

    public bool Matches(QuotaBindingMaterial material)
    {
        ArgumentNullException.ThrowIfNull(material);
        ObjectDisposedException.ThrowIf(_disposed, this);
        return QuotaBindingFingerprint.Matches(_key, material, _expectedFingerprint);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Array.Clear(_key);
    }
}
