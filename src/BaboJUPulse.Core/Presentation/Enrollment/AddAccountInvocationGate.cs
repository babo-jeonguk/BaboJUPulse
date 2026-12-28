namespace BaboJUPulse.Core.Presentation.Enrollment;

/// <summary>
/// Shared single-invocation gate held by the tray action host so overlapping Add account
/// requests cannot create a second window. It is a process-local UI admission guard, not
/// a provider reservation or persisted ownership boundary.
/// </summary>
public sealed class AddAccountInvocationGate
{
    private int _active;

    public bool TryEnter() => Interlocked.CompareExchange(ref _active, 1, 0) == 0;

    public void Exit() => Interlocked.Exchange(ref _active, 0);

    public bool IsActive => Volatile.Read(ref _active) != 0;
}
