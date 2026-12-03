using System.IO;

namespace BaboJUPulse.Core.Accounts;

/// <summary>
/// Raised when this process cannot take the application-lifetime exclusive ownership of
/// the current user's **Account Collection**. The message is safe to show to the user and
/// never contains the collection path.
/// </summary>
public sealed class AccountCollectionOwnershipException : IOException
{
    internal AccountCollectionOwnershipException(string message, Exception? innerException = null)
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
        catch (IOException exception)
        {
            throw new AccountCollectionOwnershipException(
                "BaboJUPulse could not take exclusive ownership of the local account collection. Another BaboJUPulse instance may be running for this Windows user. Close the other instance and try again.",
                exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new AccountCollectionOwnershipException(
                "BaboJUPulse could not open the local account collection for exclusive use. Check that the current Windows user can write the local application data directory, then try again.",
                exception);
        }
    }

    public void Dispose()
    {
        Interlocked.Exchange(ref _lease, null)?.Dispose();
    }
}
