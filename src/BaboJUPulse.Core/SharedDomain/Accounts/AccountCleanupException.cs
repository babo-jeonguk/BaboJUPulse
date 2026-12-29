namespace BaboJUPulse.Core.SharedDomain.Accounts;

public sealed class AccountCleanupException : Exception
{
    internal AccountCleanupException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
