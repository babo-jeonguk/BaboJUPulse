namespace BaboJUPulse.Core.SharedDomain.Startup;

public enum StartupRegistrationRegistryValueKind
{
    Missing,
    StringValue,
    Other,
}

public interface IStartupRegistrationRegistryKey : IDisposable
{
    IReadOnlyList<string> GetValueNames();

    StartupRegistrationRegistryValueKind GetValueKind(string valueName);

    string? GetStringValue(string valueName);

    void SetStringValue(string valueName, string value);

    void DeleteValue(string valueName);
}

public interface IStartupRegistrationRegistry
{
    /// <summary>Returns null when the key does not exist.</summary>
    IStartupRegistrationRegistryKey? OpenRead();

    /// <summary>Returns null when the key does not exist, so that a delete never creates it.</summary>
    IStartupRegistrationRegistryKey? OpenExistingWrite();

    IStartupRegistrationRegistryKey? OpenOrCreateWrite();
}
