using System.IO;
using System.Security;
using BaboJUPulse.Core.Startup;
using Microsoft.Win32;

namespace BaboJUPulse.Infrastructure;

/// <summary>
/// The Windows adapter for the current-user **Startup Registration**. It reads only the
/// product-owned value under the documented current-user Run key, writes the exact command
/// line supplied by the Core contract, and deletes only that value. It never expands
/// environment names, launches a stored command, reads undocumented startup-approval data,
/// or touches another application's value.
/// </summary>
internal sealed class WindowsStartupRegistrationStore : IStartupRegistrationStore
{
    internal const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal const string ValueName = "BaboJUPulse";

    public Task<StartupRegistrationStoreReadResult> ReadAsync(CancellationToken cancellationToken) =>
        Task.Run(Read, cancellationToken);

    public Task<StartupRegistrationStoreMutationResult> WriteAsync(
        string commandLine,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(commandLine);

        return Task.Run(() => Write(commandLine), cancellationToken);
    }

    public Task<StartupRegistrationStoreMutationResult> DeleteAsync(CancellationToken cancellationToken) =>
        Task.Run(Delete, cancellationToken);

    private static StartupRegistrationStoreReadResult Read()
    {
        if (!OperatingSystem.IsWindows())
        {
            return new StartupRegistrationStoreReadResult(
                StartupRegistrationStoreReadStatus.Unavailable,
                Failure: StartupRegistrationFailure.UnsupportedPlatform);
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            if (key is null)
            {
                return new StartupRegistrationStoreReadResult(StartupRegistrationStoreReadStatus.Missing);
            }

            if (!TryGetStringValue(key, out var value))
            {
                return new StartupRegistrationStoreReadResult(StartupRegistrationStoreReadStatus.Malformed);
            }

            return new StartupRegistrationStoreReadResult(
                StartupRegistrationStoreReadStatus.Present,
                value);
        }
        catch (Exception exception) when (IsExpectedRegistryFailure(exception))
        {
            return new StartupRegistrationStoreReadResult(
                StartupRegistrationStoreReadStatus.Unavailable,
                Failure: MapFailure(exception));
        }
    }

    private static StartupRegistrationStoreMutationResult Write(string commandLine)
    {
        if (!OperatingSystem.IsWindows())
        {
            return new StartupRegistrationStoreMutationResult(
                IsSuccess: false,
                StartupRegistrationFailure.UnsupportedPlatform);
        }

        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key is null)
            {
                return new StartupRegistrationStoreMutationResult(
                    IsSuccess: false,
                    StartupRegistrationFailure.AccessDenied);
            }

            key.SetValue(ValueName, commandLine, RegistryValueKind.String);
            return new StartupRegistrationStoreMutationResult(IsSuccess: true);
        }
        catch (Exception exception) when (IsExpectedRegistryFailure(exception))
        {
            return new StartupRegistrationStoreMutationResult(
                IsSuccess: false,
                MapFailure(exception));
        }
    }

    private static StartupRegistrationStoreMutationResult Delete()
    {
        if (!OperatingSystem.IsWindows())
        {
            return new StartupRegistrationStoreMutationResult(
                IsSuccess: false,
                StartupRegistrationFailure.UnsupportedPlatform);
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key is null)
            {
                return new StartupRegistrationStoreMutationResult(IsSuccess: true);
            }

            key.DeleteValue(ValueName, throwOnMissingValue: false);
            return new StartupRegistrationStoreMutationResult(IsSuccess: true);
        }
        catch (Exception exception) when (IsExpectedRegistryFailure(exception))
        {
            return new StartupRegistrationStoreMutationResult(
                IsSuccess: false,
                MapFailure(exception));
        }
    }

    private static bool TryGetStringValue(RegistryKey key, out string? value)
    {
        value = null;
        try
        {
            // REG_EXPAND_SZ would require environment expansion, which this contract does
            // not accept. Any non-string kind is preserved and reported as malformed.
            if (key.GetValueKind(ValueName) != RegistryValueKind.String)
            {
                return false;
            }

            value = key.GetValue(
                ValueName,
                defaultValue: null,
                RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
            return value is not null;
        }
        catch (ArgumentException)
        {
            // The value disappeared between opening the key and reading it.
            return false;
        }
    }

    private static bool IsExpectedRegistryFailure(Exception exception) =>
        exception is SecurityException or
            UnauthorizedAccessException or
            IOException or
            PlatformNotSupportedException or
            InvalidOperationException or
            ObjectDisposedException;

    private static StartupRegistrationFailure MapFailure(Exception exception) => exception switch
    {
        SecurityException or UnauthorizedAccessException => StartupRegistrationFailure.AccessDenied,
        PlatformNotSupportedException => StartupRegistrationFailure.UnsupportedPlatform,
        _ => StartupRegistrationFailure.StorageFailure,
    };
}
