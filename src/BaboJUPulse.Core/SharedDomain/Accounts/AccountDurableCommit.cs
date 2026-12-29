namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// The post-commit notification for a new Account. It runs after the collection write is
/// durable and before activation, so a pending admission slot can become a configured
/// record without exposing a window where neither count includes it.
/// </summary>
internal sealed class AccountDurableCommit
{
    private readonly Func<Task>? _notify;

    internal AccountDurableCommit(Func<Task>? notify)
    {
        _notify = notify;
    }

    internal Task NotifyAsync() =>
        _notify is null
            ? Task.CompletedTask
            : _notify();
}
