namespace TemperatureMetricsProbe;

internal sealed class CpuWorkload : IDisposable
{
    private readonly CancellationTokenSource _cancellation = new();
    private Task? _task;
    private bool _disposed;

    public void Start(TimeSpan duration)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_task is not null)
        {
            throw new InvalidOperationException("The CPU workload can only be started once.");
        }

        _cancellation.CancelAfter(duration);
        _task = Task.Run(
            () => Parallel.For(
                0,
                Environment.ProcessorCount,
                new ParallelOptions { CancellationToken = _cancellation.Token },
                _ => Burn(_cancellation.Token)),
            _cancellation.Token);
    }

    public async Task StopAsync()
    {
        if (_task is null)
        {
            return;
        }

        await _cancellation.CancelAsync().ConfigureAwait(false);
        try
        {
            await _task.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_cancellation.IsCancellationRequested)
        {
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cancellation.Dispose();
    }

    private static void Burn(CancellationToken cancellationToken)
    {
        long value = 1;
        while (!cancellationToken.IsCancellationRequested)
        {
            value = unchecked((value * 1_103_515_245) + 12_345);
        }

        GC.KeepAlive(value);
    }
}
