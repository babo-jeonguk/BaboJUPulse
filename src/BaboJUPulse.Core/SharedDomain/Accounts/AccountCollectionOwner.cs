using System.IO;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// Base failure for this process not taking the application-lifetime exclusive ownership
/// of the current user's **Account Collection**. The concrete type distinguishes confirmed
/// contention from an access or storage failure. Messages are safe to show to the user and
/// never contain the collection path.
/// </summary>
public class AccountCollectionOwnershipException : IOException
{
    internal AccountCollectionOwnershipException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Another BaboJUPulse process for the same Windows user holds the collection owner. The
/// current process must exit without creating a second tray, sampling, or runtime host.
/// </summary>
public sealed class AccountCollectionContentionException : AccountCollectionOwnershipException
{
    internal AccountCollectionContentionException(Exception? innerException = null)
        : base(
            "Another BaboJUPulse instance is already running for this Windows user. This instance will exit without starting a second tray icon or monitoring host.",
            innerException)
    {
    }
}

/// <summary>
/// Ownership could not be acquired for a reason other than confirmed contention, such as a
/// permission, path, or local storage failure. Account behavior is unavailable, but the
/// caller may keep the ordinary tray-first failure presentation.
/// </summary>
public sealed class AccountCollectionAccessException : AccountCollectionOwnershipException
{
    internal AccountCollectionAccessException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// One application-lifetime exclusive owner for the current user's **Account Collection**
/// and its in-process Account runtime. Ownership is a same-directory OS file handle opened
/// without sharing, so another BaboJUPulse process for the same user cannot read, activate,
/// or mutate the collection while this owner is alive. The operating system closes the
/// handle on normal or abnormal process termination, so a leftover owner file never
/// becomes a stale permanent lockout. This boundary assumes a local filesystem that honors
/// OS file-sharing semantics; a network or otherwise non-cooperating filesystem is
/// unsupported.
/// </summary>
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

    /// <summary>
    /// Acquires ownership before the caller reads or activates any Account or performs a
    /// protected-state mutation. The short collection write lease stays independent and is
    /// held only around one mutation.
    /// </summary>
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

            // FileShare.None denies a second owner and leaves the short-lived
            // accounts.json.lock mutation lease untouched. FileMode.OpenOrCreate makes a
            // file left by an earlier crashed process harmless: it is a path, not a lock.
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
    /// Recognizes the platform's file-sharing or lock failure without classifying every IO
    /// error as another instance. Windows reports HRESULT 0x80070020/0x80070021; .NET on
    /// Unix reports the raw errno for a conflicting exclusive open.
    /// </summary>
    internal static bool IsContention(IOException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var code = exception.HResult;
        return code is WindowsSharingViolation or WindowsLockViolation or UnixResourceBusy ||
            (code & 0xFFFF) is WindowsSharingViolation or WindowsLockViolation;
    }
}
