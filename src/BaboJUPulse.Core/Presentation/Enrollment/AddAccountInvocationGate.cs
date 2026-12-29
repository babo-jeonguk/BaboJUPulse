namespace BaboJUPulse.Core.Presentation.Enrollment;

/// <summary>Stops a second window only. It is not a provider reservation.</summary>
public sealed class AddAccountInvocationGate
{
    private int _active;

    public bool TryEnter() => Interlocked.CompareExchange(ref _active, 1, 0) == 0;

    public void Exit() => Interlocked.Exchange(ref _active, 0);

    public bool IsActive => Volatile.Read(ref _active) != 0;
}
