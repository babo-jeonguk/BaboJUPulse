using BaboJUPulse.Core.Accounts;

namespace BaboJUPulse.Core.Tests;

internal sealed class InMemoryAccountKeyStore : IAccountKeyStore
{
    private readonly Dictionary<string, byte[]> _entries = new(StringComparer.Ordinal);

    internal int Count => _entries.Count;

    public void Write(string target, ReadOnlySpan<byte> key) => _entries[target] = key.ToArray();

    public byte[]? Read(string target) =>
        _entries.TryGetValue(target, out var value) ? value.ToArray() : null;

    public bool Delete(string target) => _entries.Remove(target);

    internal bool Contains(string target) => _entries.ContainsKey(target);
}

internal sealed class RecordingAccountActivation : IAccountActivation
{
    internal bool Fail { get; set; }

    internal int Calls { get; private set; }

    internal byte[]? LastKey { get; private set; }

    internal AccountConfiguration? LastConfiguration { get; private set; }

    public Task ActivateAsync(AccountConfiguration configuration, byte[] key)
    {
        Calls++;
        LastConfiguration = configuration;
        LastKey = key.ToArray();
        if (Fail)
        {
            throw new ArgumentException("The test activation failed.");
        }

        return Task.CompletedTask;
    }
}
