namespace BaboJUPulse.Core.Tests;

/// <summary>Runs posted work on the thread pool with itself as the current context.</summary>
internal sealed class MarkedSynchronizationContext : SynchronizationContext
{
    internal Task Start(Func<Task> action)
    {
        var previous = Current;
        SetSynchronizationContext(this);
        try
        {
            return action();
        }
        finally
        {
            SetSynchronizationContext(previous);
        }
    }

    public override void Post(SendOrPostCallback d, object? state) =>
        ThreadPool.QueueUserWorkItem(_ =>
        {
            SetSynchronizationContext(this);
            try
            {
                d(state);
            }
            finally
            {
                SetSynchronizationContext(null);
            }
        });
}
