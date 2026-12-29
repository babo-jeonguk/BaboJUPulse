namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// Notify after the collection write is durable and before activation, so that the new **Account** is
/// always counted, as pending or as configured.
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
