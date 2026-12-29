namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>Messages are shown to the user and never contain the collection path.</summary>
public class AccountCollectionOwnershipException : IOException
{
    internal AccountCollectionOwnershipException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

public sealed class AccountCollectionContentionException : AccountCollectionOwnershipException
{
    internal AccountCollectionContentionException(Exception? innerException = null)
        : base(
            "Another BaboJUPulse instance is already running for this Windows user. This instance will exit without starting a second tray icon or monitoring host.",
            innerException)
    {
    }
}

public sealed class AccountCollectionAccessException : AccountCollectionOwnershipException
{
    internal AccountCollectionAccessException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

/// <summary>Needs a local file system that honors file sharing. A network share is unsupported.</summary>
public sealed class AccountCollectionOwner : IDisposable
{
    internal const string OwnerFileSuffix = ".owner";

    private const int WindowsSharingViolation = 32;
    private const int WindowsLockViolation = 33;
    private const int UnixResourceBusy = 11;

    private FileStream? _lease;

    private AccountCollectionOwner(FileStream lease)
    {
        _lease = lease;
    }

    public static AccountCollectionOwner Acquire(string accountCollectionPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountCollectionPath);

        var ownerPath = accountCollectionPath + OwnerFileSuffix;
        var directory = Path.GetDirectoryName(ownerPath);

        try
        {
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // FileShare.None denies a second owner. OpenOrCreate accepts a file that a crashed process
            // left behind: the open handle is the lock, not the file.
            var lease = new FileStream(
                ownerPath,
                FileMode.OpenOrCreate,
                FileAccess.ReadWrite,
                FileShare.None,
                bufferSize: 1,
                FileOptions.None);
            return new AccountCollectionOwner(lease);
        }
        catch (IOException exception) when (IsContention(exception))
        {
            throw new AccountCollectionContentionException(exception);
        }
        catch (IOException exception)
        {
            throw new AccountCollectionAccessException(
                "BaboJUPulse could not open the local account collection for exclusive use because of a local storage failure. Check that the local application data directory is available and writable, then try again.",
                exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new AccountCollectionAccessException(
                "BaboJUPulse could not open the local account collection for exclusive use. Check that the current Windows user can write the local application data directory, then try again.",
                exception);
        }
    }

    public void Dispose()
    {
        Interlocked.Exchange(ref _lease, null)?.Dispose();
    }

    /// <summary>
    /// Windows reports HRESULT 0x80070020 or 0x80070021. .NET on Unix reports the raw errno of a
    /// conflicting open.
    /// </summary>
    internal static bool IsContention(IOException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var code = exception.HResult;
        return code is WindowsSharingViolation or WindowsLockViolation or UnixResourceBusy ||
            (code & 0xFFFF) is WindowsSharingViolation or WindowsLockViolation;
    }
}
