namespace BaboJUPulse.Core.SharedDomain.Accounts;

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
