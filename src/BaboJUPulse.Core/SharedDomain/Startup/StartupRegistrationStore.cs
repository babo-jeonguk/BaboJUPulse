using System.Security;

namespace BaboJUPulse.Core.SharedDomain.Startup;

/// <summary>
/// Platform-neutral store for the current-user **Startup Registration**. It opens the
/// documented Run key through a narrow registry boundary, distinguishes an absent value
/// from a malformed kind, writes the exact command line supplied by the Core contract, and
/// deletes only the product-owned value. A read never creates or modifies the key or value.
/// </summary>
public sealed class StartupRegistrationStore : IStartupRegistrationStore
{
    private readonly IStartupRegistrationRegistry _registry;
    private readonly string _valueName;

    public StartupRegistrationStore(
        IStartupRegistrationRegistry registry,
        string valueName)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentException.ThrowIfNullOrWhiteSpace(valueName);

        _registry = registry;
        _valueName = valueName;
    }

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

    private StartupRegistrationStoreReadResult Read()
    {
        try
        {
            using var key = _registry.OpenRead();
            if (key is null)
            {
                return new StartupRegistrationStoreReadResult(StartupRegistrationStoreReadStatus.Missing);
            }

            if (!ContainsProductValue(key.GetValueNames()))
            {
                return new StartupRegistrationStoreReadResult(StartupRegistrationStoreReadStatus.Missing);
            }

            var kind = ReadObservedKind(key);
            return kind switch
            {
                StartupRegistrationRegistryValueKind.Missing => new StartupRegistrationStoreReadResult(
                    StartupRegistrationStoreReadStatus.Missing),
                StartupRegistrationRegistryValueKind.Other => new StartupRegistrationStoreReadResult(
                    StartupRegistrationStoreReadStatus.Malformed),
                StartupRegistrationRegistryValueKind.StringValue => ReadStringValue(key),
                _ => new StartupRegistrationStoreReadResult(StartupRegistrationStoreReadStatus.Malformed),
            };
        }
        catch (Exception exception) when (IsExpectedRegistryFailure(exception))
        {
            return new StartupRegistrationStoreReadResult(
                StartupRegistrationStoreReadStatus.Unavailable,
                Failure: MapFailure(exception));
        }
    }

    private StartupRegistrationRegistryValueKind ReadObservedKind(
        IStartupRegistrationRegistryKey key)
    {
        try
        {
            return key.GetValueKind(_valueName);
        }
        catch (Exception exception) when (exception is IOException or ArgumentException)
        {
            // A failed kind read is ambiguous. Only an explicit second observation that
            // the product value is gone may authorize the absent state; otherwise the
            // failure stays unavailable and no mutation can be authorized from it.
            if (!ContainsProductValue(key.GetValueNames()))
            {
                return StartupRegistrationRegistryValueKind.Missing;
            }

            throw;
        }
    }

    private StartupRegistrationStoreReadResult ReadStringValue(IStartupRegistrationRegistryKey key)
    {
        var value = key.GetStringValue(_valueName);
        return value is null
            ? new StartupRegistrationStoreReadResult(StartupRegistrationStoreReadStatus.Malformed)
            : new StartupRegistrationStoreReadResult(StartupRegistrationStoreReadStatus.Present, value);
    }

    private StartupRegistrationStoreMutationResult Write(string commandLine)
    {
        try
        {
            using var key = _registry.OpenOrCreateWrite();
            if (key is null)
            {
                return new StartupRegistrationStoreMutationResult(
                    IsSuccess: false,
                    StartupRegistrationFailure.AccessDenied);
            }

            key.SetStringValue(_valueName, commandLine);
            return new StartupRegistrationStoreMutationResult(IsSuccess: true);
        }
        catch (Exception exception) when (IsExpectedRegistryFailure(exception))
        {
            return new StartupRegistrationStoreMutationResult(
                IsSuccess: false,
                MapFailure(exception));
        }
    }

    private StartupRegistrationStoreMutationResult Delete()
    {
        try
        {
            using var key = _registry.OpenExistingWrite();
            if (key is null)
            {
                return new StartupRegistrationStoreMutationResult(IsSuccess: true);
            }

            key.DeleteValue(_valueName);
            return new StartupRegistrationStoreMutationResult(IsSuccess: true);
        }
        catch (Exception exception) when (IsExpectedRegistryFailure(exception))
        {
            return new StartupRegistrationStoreMutationResult(
                IsSuccess: false,
                MapFailure(exception));
        }
    }

    private bool ContainsProductValue(IReadOnlyList<string> valueNames)
    {
        foreach (var name in valueNames)
        {
            if (string.Equals(name, _valueName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsExpectedRegistryFailure(Exception exception) =>
        exception is SecurityException or
            UnauthorizedAccessException or
            IOException or
            PlatformNotSupportedException or
            InvalidOperationException or
            ObjectDisposedException or
            ArgumentException or
            NotSupportedException;

    private static StartupRegistrationFailure MapFailure(Exception exception) => exception switch
    {
        SecurityException or UnauthorizedAccessException => StartupRegistrationFailure.AccessDenied,
        PlatformNotSupportedException => StartupRegistrationFailure.UnsupportedPlatform,
        _ => StartupRegistrationFailure.StorageFailure,
    };
}
