using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace BaboJUPulse.TaskbarNativeHostPoc;

/// <summary>
/// Owns the background UI Automation scan so the controller never performs
/// shell calls on the UI thread. At most one scan is in flight. A slow scan is
/// reported and left to finish instead of starting an unbounded pile of work.
/// </summary>
internal sealed class OccupancyScanCoordinator : IDisposable
{
    private const int SlowThresholdSeconds = 5;

    private readonly PocLog _log;
    private readonly DispatcherTimer _pollTimer;
    private readonly Func<Task> _onScanReady;
    private Task<TaskbarOccupancy>? _pending;
    private CancellationTokenSource? _cancellation;
    private DateTimeOffset? _startedAt;
    private bool _timeoutLogged;
    private bool _isDisposed;

    public OccupancyScanCoordinator(Dispatcher dispatcher, PocLog log, Func<Task> onScanReady)
    {
        ArgumentNullException.ThrowIfNull(onScanReady);
        _log = log;
        _onScanReady = onScanReady;
        _pollTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(200),
        };
        _pollTimer.Tick += OnPollTick;
    }

    private async void OnPollTick(object? sender, EventArgs e)
    {
        _pollTimer.Stop();
        await _onScanReady();
    }

    public async Task<(TaskbarOccupancy? Occupancy, bool IsPending)> GetAsync(
        TaskbarSnapshot taskbar,
        bool simulateDiscoveryFailure)
    {
        if (_isDisposed)
        {
            return (null, false);
        }

        if (simulateDiscoveryFailure)
        {
            _log.Write("occupancy:simulated-discovery-failure");
            return (null, false);
        }

        if (_pending is { IsCompleted: false })
        {
            if (_startedAt is { } startedAt
                && (DateTimeOffset.UtcNow - startedAt).TotalSeconds >= SlowThresholdSeconds
                && !_timeoutLogged)
            {
                _timeoutLogged = true;
                _log.Write(
                    $"occupancy:scan-slow elapsedMs={(DateTimeOffset.UtcNow - startedAt).TotalMilliseconds:F0}");
            }

            return (null, true);
        }

        if (_pending is { IsCompleted: true })
        {
            var completed = _pending;
            _pending = null;
            _startedAt = null;
            _timeoutLogged = false;
            var cancellation = _cancellation;
            _cancellation = null;

            try
            {
                var result = await completed;
                if (!result.Success)
                {
                    _log.Write(
                        $"occupancy:unavailable reason={result.FailureReason} "
                        + $"elapsedMs={result.ElapsedMilliseconds}");
                    return (null, false);
                }

                _log.Write(
                    $"occupancy:ready buttons={result.ButtonCount} regions={result.Regions.Count} "
                    + $"scale={result.NormalizationScale:F2} elapsedMs={result.ElapsedMilliseconds}");
                return (result, false);
            }
            catch (OperationCanceledException)
            {
                _log.Write("occupancy:cancelled");
                return (null, false);
            }
            catch (COMException exception)
            {
                _log.Write(
                    $"occupancy:com-failed type={exception.GetType().Name} message={exception.Message}");
                return (null, false);
            }
            catch (InvalidOperationException exception)
            {
                _log.Write(
                    $"occupancy:failed type={exception.GetType().Name} message={exception.Message}");
                return (null, false);
            }
            finally
            {
                cancellation?.Dispose();
            }
        }

        var taskbarHandle = taskbar.Handle;
        var taskbarBounds = taskbar.Bounds;
        _cancellation = new CancellationTokenSource();
        var token = _cancellation.Token;
        _startedAt = DateTimeOffset.UtcNow;
        _timeoutLogged = false;
        _pending = Task.Run(
            () => UiaTaskbarScanner.Scan(taskbarHandle, taskbarBounds, token),
            token);
        _log.Write("occupancy:scan-started");
        _pollTimer.Stop();
        _pollTimer.Start();
        return (null, true);
    }

    public void Cancel()
    {
        var cancellation = _cancellation;
        var pending = _pending;
        _cancellation = null;
        _pending = null;
        _startedAt = null;
        _timeoutLogged = false;
        _pollTimer.Stop();

        if (cancellation is not null)
        {
            cancellation.Cancel();
            if (pending is { IsCompleted: false })
            {
                _ = pending.ContinueWith(
                    _ => cancellation.Dispose(),
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
            else
            {
                cancellation.Dispose();
            }
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _pollTimer.Tick -= OnPollTick;
        _pollTimer.Stop();
        Cancel();
        _cancellation?.Dispose();
        GC.SuppressFinalize(this);
    }
}
