using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Tests;

internal sealed class FakeStartupRegistrationRegistry : IStartupRegistrationRegistry
{
    public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool KeyExists { get; set; } = true;

    public bool ValueKindIsString { get; set; } = true;

    public Exception? OpenReadFailure { get; set; }

    public Exception? OpenExistingWriteFailure { get; set; }

    public Exception? OpenOrCreateWriteFailure { get; set; }

    public Exception? GetValueKindFailure { get; set; }

    public Exception? SetValueFailure { get; set; }

    public Exception? DeleteValueFailure { get; set; }

    public bool RemoveValueBeforeKindRead { get; set; }

    public bool OpenExistingWriteReturnsNull { get; set; }

    public bool OpenOrCreateWriteReturnsNull { get; set; }

    public int OpenReadCount { get; private set; }

    public int OpenExistingWriteCount { get; private set; }

    public int OpenOrCreateWriteCount { get; private set; }

    public int WriteCount { get; private set; }

    public int DeleteCount { get; private set; }

    public bool KeyCreated { get; private set; }

    public IStartupRegistrationRegistryKey? OpenRead()
    {
        OpenReadCount++;
        if (OpenReadFailure is { } exception)
        {
            throw exception;
        }

        return KeyExists ? new FakeRegistryKey(this) : null;
    }

    public IStartupRegistrationRegistryKey? OpenExistingWrite()
    {
        OpenExistingWriteCount++;
        if (OpenExistingWriteFailure is { } exception)
        {
            throw exception;
        }

        if (OpenExistingWriteReturnsNull)
        {
            return null;
        }

        return KeyExists ? new FakeRegistryKey(this) : null;
    }

    public IStartupRegistrationRegistryKey? OpenOrCreateWrite()
    {
        OpenOrCreateWriteCount++;
        if (OpenOrCreateWriteFailure is { } exception)
        {
            throw exception;
        }

        if (OpenOrCreateWriteReturnsNull)
        {
            return null;
        }

        if (!KeyExists)
        {
            KeyExists = true;
            KeyCreated = true;
        }

        return new FakeRegistryKey(this);
    }

    private string? GetValue(string valueName) =>
        Values.TryGetValue(valueName, out var value) ? value : null;

    private void SetValue(string valueName, string value)
    {
        if (SetValueFailure is { } exception)
        {
            throw exception;
        }

        Values[valueName] = value;
        WriteCount++;
    }

    private void DeleteValue(string valueName)
    {
        if (DeleteValueFailure is { } exception)
        {
            throw exception;
        }

        if (Values.Remove(valueName))
        {
            DeleteCount++;
        }
    }

    private sealed class FakeRegistryKey : IStartupRegistrationRegistryKey
    {
        private FakeStartupRegistrationRegistry? _owner;

        internal FakeRegistryKey(FakeStartupRegistrationRegistry owner) => _owner = owner;

        public IReadOnlyList<string> GetValueNames() =>
            _owner is { } owner ? [.. owner.Values.Keys] : [];

        public StartupRegistrationRegistryValueKind GetValueKind(string valueName)
        {
            if (_owner is not { } owner || !owner.Values.ContainsKey(valueName))
            {
                return StartupRegistrationRegistryValueKind.Missing;
            }

            if (owner.RemoveValueBeforeKindRead)
            {
                owner.Values.Remove(valueName);
                throw new IOException("The value disappeared during the kind read.");
            }

            if (owner.GetValueKindFailure is { } exception)
            {
                throw exception;
            }

            return owner.ValueKindIsString
                ? StartupRegistrationRegistryValueKind.StringValue
                : StartupRegistrationRegistryValueKind.Other;
        }

        public string? GetStringValue(string valueName) =>
            _owner?.GetValue(valueName);

        public void SetStringValue(string valueName, string value) =>
            _owner?.SetValue(valueName, value);

        public void DeleteValue(string valueName) =>
            _owner?.DeleteValue(valueName);

        public void Dispose() => _owner = null;
    }
}
