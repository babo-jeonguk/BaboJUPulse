namespace BaboJUPulse.Core.SharedDomain.Startup;

/// <summary>
/// The value kind observed at the platform registry boundary. A missing name is distinct
/// from a present name with an unsupported kind.
/// </summary>
public enum StartupRegistrationRegistryValueKind
{
    Missing,
    StringValue,
    Other,
}

/// <summary>
/// One opened current-user Run key at the platform boundary. The interface is deliberately
/// narrow: it can inspect names and the product-owned value, set one string value, and
/// delete one value. It does not expose another application's data or startup policy.
/// </summary>
public interface IStartupRegistrationRegistryKey : IDisposable
{
    IReadOnlyList<string> GetValueNames();

    StartupRegistrationRegistryValueKind GetValueKind(string valueName);

    string? GetStringValue(string valueName);

    void SetStringValue(string valueName, string value);

    void DeleteValue(string valueName);
}

/// <summary>
/// Opens the documented current-user Run key for the startup registration store. The
/// implementation owns Windows registry interop; the store owns absence, kind, and failure
/// classification so a fake key can exercise the real logic without Windows.
/// </summary>
public interface IStartupRegistrationRegistry
{
    /// <summary>Opens the existing key read-only. Returns null when the key does not exist.</summary>
    IStartupRegistrationRegistryKey? OpenRead();

    /// <summary>
    /// Opens the existing key for write without creating it. Returns null when the key does
    /// not exist, so a delete never creates the Run key as a side effect.
    /// </summary>
    IStartupRegistrationRegistryKey? OpenExistingWrite();

    /// <summary>Opens the key for write, creating it when necessary.</summary>
    IStartupRegistrationRegistryKey? OpenOrCreateWrite();
}
