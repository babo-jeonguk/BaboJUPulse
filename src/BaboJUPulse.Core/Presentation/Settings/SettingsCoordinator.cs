namespace BaboJUPulse.Core.Presentation.Settings;

/// <summary>
/// Owns the Settings window for the tray: the shared first load of the preferences, one
/// window at a time, Apply, and shutdown. Load and open on the thread that owns the
/// windows; continuations stay on that context. A stop may come from any thread.
/// </summary>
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

    /// <summary>Canceled when Settings stops.</summary>
    public CancellationToken LifetimeToken => _workGate.Token;

    /// <summary>Completes after a stop, once every admitted load, window, and Apply has ended.</summary>
    public Task Completion => _workGate.Completion;

    /// <summary>
    /// Loads the preferences and publishes them, or shares a load that already succeeded.
    /// A load that failed or was canceled is tried again on the next request.
    /// </summary>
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
    /// Opens the Settings window and completes when it has closed. While a window is
    /// opening or open, brings that one to the front instead.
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
    /// Closes the window and cancels admitted work. Returns true if that work did not end
    /// within <paramref name="grace"/>; <see cref="Completion"/> still tracks its end.
    /// </summary>
    public Task<bool> StopAsync(TimeSpan grace) =>
        _workGate.StopAsync(grace, _window.CloseActiveWindowForShutdown);

    public void Dispose()
    {
        _workGate.Dispose();
        _window.CloseActiveWindowForShutdown();
    }
}
