using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

/// <summary>
/// Owns unified Settings admission, coalescing/focus of the single modal draft, shared
/// initial loading, and shutdown lifecycle for the tray host.
/// </summary>
internal sealed class SettingsCoordinator : IDisposable
{
    private readonly CoordinatorWorkGate _workGate = new();
    private readonly SettingsInitialLoadCoordinator _initialLoad;
    private readonly SettingsDialogRunCoordinator _dialogRun;
    private readonly object _openGate = new();
    private int _opening;

    internal SettingsCoordinator(SettingsCoordinatorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _initialLoad = new SettingsInitialLoadCoordinator(context, _workGate);
        _dialogRun = new SettingsDialogRunCoordinator(context, _initialLoad, _workGate);
    }

    internal CancellationToken LifetimeToken => _workGate.Token;

    internal Task Completion => _workGate.Completion;

    internal async Task LoadAsync(CancellationToken cancellationToken)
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

    internal async Task OpenSettingsAsync(CancellationToken cancellationToken)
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
                _dialogRun.FocusActiveDialog();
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

            await _dialogRun.RunAsync(linked.Token).ConfigureAwait(true);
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

    internal Task<bool> StopAsync(TimeSpan grace) =>
        _workGate.StopAsync(grace, _dialogRun.CloseActiveDialogForShutdown);

    public void Dispose()
    {
        _workGate.Dispose();
        _dialogRun.CloseActiveDialogForShutdown();
    }
}
