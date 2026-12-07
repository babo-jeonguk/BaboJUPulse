using System.IO;
using BaboJUPulse.Core.Startup;
using Microsoft.Win32;

namespace BaboJUPulse.Infrastructure;

/// <summary>
/// The Windows registry boundary for the current-user **Startup Registration**. It opens
/// only the documented current-user Run key, reads with environment expansion disabled,
/// and exposes one value name at a time to the platform-neutral store. It never launches a
/// stored command, reads undocumented startup-approval data, or touches another
/// application's value.
/// </summary>
internal sealed class WindowsStartupRegistrationRegistry : IStartupRegistrationRegistry
{
    internal const string ValueName = "BaboJUPulse";

    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public IStartupRegistrationRegistryKey? OpenRead()
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(
                "Current-user startup registration is supported only on Windows.");
        }

        var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        return key is null ? null : new WindowsRegistryKey(key);
    }

    public IStartupRegistrationRegistryKey? OpenExistingWrite()
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(
                "Current-user startup registration is supported only on Windows.");
        }

        var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        return key is null ? null : new WindowsRegistryKey(key);
    }

    public IStartupRegistrationRegistryKey? OpenOrCreateWrite()
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(
                "Current-user startup registration is supported only on Windows.");
        }

        var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
        return key is null ? null : new WindowsRegistryKey(key);
    }

    private sealed class WindowsRegistryKey : IStartupRegistrationRegistryKey
    {
        private readonly RegistryKey _key;

        internal WindowsRegistryKey(RegistryKey key) => _key = key;

        public IReadOnlyList<string> GetValueNames() => _key.GetValueNames();

        public StartupRegistrationRegistryValueKind GetValueKind(string valueName)
        {
            try
            {
                return _key.GetValueKind(valueName) == RegistryValueKind.String
                    ? StartupRegistrationRegistryValueKind.StringValue
                    : StartupRegistrationRegistryValueKind.Other;
            }
            catch (IOException)
            {
                // The value disappeared after the names were inspected.
                return StartupRegistrationRegistryValueKind.Missing;
            }
            catch (ArgumentException)
            {
                return StartupRegistrationRegistryValueKind.Missing;
            }
        }

        public string? GetStringValue(string valueName) =>
            _key.GetValue(
                valueName,
                defaultValue: null,
                RegistryValueOptions.DoNotExpandEnvironmentNames) as string;

        public void SetStringValue(string valueName, string value) =>
            _key.SetValue(valueName, value, RegistryValueKind.String);

        public void DeleteValue(string valueName) =>
            _key.DeleteValue(valueName, throwOnMissingValue: false);

        public void Dispose() => _key.Dispose();
    }
}
