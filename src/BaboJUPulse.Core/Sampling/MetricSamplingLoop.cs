namespace BaboJUPulse.Core.Sampling;

/// <summary>
/// Runs one collector's sequential sampling loop. A tick waits for the previous
/// acquisition, so the same collector cannot overlap itself. A result that arrives
/// after cancellation is not published, which keeps late work away from a closing
/// host. Independent loops isolate a slow or failing collector. An unexpected
/// exception produces an explicit failed reading and then faults the loop, so the
/// failure is visible instead of silently freezing the last value.
/// </summary>
public sealed class MetricSamplingLoop<T>
{
    private readonly TimeSpan _interval;
    private readonly Func<CancellationToken, Task<T>> _collect;
    private readonly Action<T> _publish;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Func<Exception, T>? _createFailedReading;

    public MetricSamplingLoop(
        TimeSpan interval,
        Func<CancellationToken, Task<T>> collect,
        Action<T> publish,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        Func<Exception, T>? createFailedReading = null)
    {
        if (interval <= TimeSpan.Zero)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(interval, TimeSpan.Zero);
        }

        ArgumentNullException.ThrowIfNull(collect);
        ArgumentNullException.ThrowIfNull(publish);

        _interval = interval;
        _collect = collect;
        _publish = publish;
        _delay = delay ?? Task.Delay;
        _createFailedReading = createFailedReading;
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            T reading;
            try
            {
                reading = await _collect(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                PublishFailedReading(exception);
                throw;
            }

            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            _publish(reading);

            try
            {
                await _delay(_interval, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                PublishFailedReading(exception);
                throw;
            }
        }
    }

    private void PublishFailedReading(Exception exception)
    {
        if (_createFailedReading is not null)
        {
            _publish(_createFailedReading(exception));
        }
    }
}
