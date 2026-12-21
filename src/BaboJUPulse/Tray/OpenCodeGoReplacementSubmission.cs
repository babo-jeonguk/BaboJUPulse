using System.Security.Cryptography;

namespace BaboJUPulse.Tray;

/// <summary>
/// Owned single-use key material transferred from the fixed standalone OpenCode Go
/// replacement dialog before its window closes. Disposal zeroes any unconsumed buffer.
/// </summary>
internal sealed class OpenCodeGoReplacementSubmission : IDisposable
{
    private byte[]? _key;

    internal OpenCodeGoReplacementSubmission(string alias, byte[] key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(alias);
        ArgumentNullException.ThrowIfNull(key);
        Alias = alias;
        _key = key;
    }

    internal string Alias { get; }

    internal ReadOnlyMemory<byte> Key =>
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
