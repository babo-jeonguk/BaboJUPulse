namespace BaboJUPulse.Core.Presentation.Settings;

/// <summary>Load and open on the thread that owns the windows. A stop may come from any thread.</summary>
public sealed class SettingsCoordinator : IDisposable
{
    private readonly CoordinatorWorkGate _workGate = new();
    private readonly SettingsInitialLoad _initialLoad;
    private readonly SettingsWindowPresenter _window;
    private readonly object _openGate = new();
    private int _opening;

    public SettingsCoordinator(SettingsCoordinatorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _initialLoad = new SettingsInitialLoad(context, _workGate);
        _window = new SettingsWindowPresenter(context, _initialLoad, _workGate);
    }

    public CancellationToken LifetimeToken => _workGate.Token;

    /// <summary>
    /// Completes after a stop, once every admitted load, window, and Apply, and every cancellation
    /// callback, has ended.
    /// </summary>
    public Task Completion => _workGate.Completion;

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (!_workGate.TryEnter())
        {
            throw new OperationCanceledException("Settings have stopped.");
        }

        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(
                _workGate.Token,
                cancellationToken);
            await _initialLoad.EnsureLoadedAsync(linked.Token).ConfigureAwait(true);
        }
        finally
        {
            _workGate.Exit();
        }
    }

    /// <summary>
    /// Completes when the window that this call opened has closed. A call that finds one open only
    /// focuses it and does not wait.
    /// </summary>
    public async Task OpenSettingsAsync(CancellationToken cancellationToken)
    {
        var admitted = false;
        lock (_openGate)
        {
            if (_workGate.IsStopping || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (_opening == 0 && _workGate.TryEnter())
            {
                _opening = 1;
                admitted = true;
            }
            else if (_opening != 0)
            {
                _window.FocusActiveWindow();
                return;
            }
        }

        if (!admitted)
        {
            return;
        }

        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(
                _workGate.Token,
                cancellationToken);
            try
            {
                await _initialLoad.EnsureLoadedAsync(linked.Token).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            await _window.RunAsync(linked.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            lock (_openGate)
            {
                _opening = 0;
            }

            _workGate.Exit();
        }
    }

    /// <summary>
    /// Returns true when admitted work or a cancellation callback still runs after
    /// <paramref name="grace"/>; <see cref="Completion"/> tracks its end.
    /// </summary>
    public Task<bool> StopAsync(TimeSpan grace) =>
        _workGate.StopAsync(grace, _window.CloseActiveWindowForShutdown);

    public void Dispose()
    {
        _workGate.Dispose();
        _window.CloseActiveWindowForShutdown();
    }
}
