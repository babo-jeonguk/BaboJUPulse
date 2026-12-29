using System.Security.Cryptography;
using BaboJUPulse.Core.SharedDomain.Accounts;

namespace BaboJUPulse.Core.Presentation.Enrollment;

/// <summary>
/// The confirmed new key of an **Account** and the request that enrolls it. It owns the key
/// buffer from its construction, before the key dialog closes. Disposal zeroes the buffer.
/// </summary>
public sealed class KeyReplacementSubmission : IDisposable
{
    private byte[]? _key;

    public KeyReplacementSubmission(AccountEnrollmentRequest request, byte[] key)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(key);
        Request = request;
        _key = key;
    }

    public AccountEnrollmentRequest Request { get; }

    public ReadOnlyMemory<byte> Key =>
        _key is { } key ? key : ReadOnlyMemory<byte>.Empty;

    public void Dispose()
    {
        var key = Interlocked.Exchange(ref _key, null);
        if (key is not null)
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }
}
