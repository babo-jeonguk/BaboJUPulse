namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// Raised when an account transaction cannot complete its protected-entry or
/// configuration cleanup. The operation is not reported as successful; the remaining
/// state is retained so the user can retry removal or rebind rather than losing track of
/// an incomplete account.
/// </summary>
public sealed class AccountCleanupException : Exception
{
    internal AccountCleanupException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
