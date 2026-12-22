using System.ComponentModel;
using System.Windows;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

/// <summary>
/// Owns one Add account invocation: initialization, explicit confirmation, deferred
/// close while committing, teardown, and stale UI suppression after the window closes.
/// </summary>
internal sealed class AddAccountWindowController
{
    private readonly AddAccountWindow _window;
    private readonly AccountAddFlowHost _host;
    private readonly ProviderEnrollmentFlow _enrollmentFlow;
    private readonly CancellationToken _lifetimeToken;
    private readonly AddAccountFlowCoordinator _coordinator;
    private readonly AddAccountWindowView _view;
    private readonly ClaudeCodeSetupReopen? _reopen;
    private bool _loadedInitialized;
    private bool _closeDeferred;
    private bool _inClosing;
    private bool _allowClose;
    private bool _confirmInProgress;
    private bool _disposed;

    internal AddAccountWindowController(
        AddAccountWindow window,
        AccountAddFlowHost host,
        ProviderEnrollmentFlow enrollmentFlow,
        CancellationToken lifetimeToken,
        ClaudeCodeSetupReopen? reopen = null)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(enrollmentFlow);
        _window = window;
        _host = host;
        _enrollmentFlow = enrollmentFlow;
        _lifetimeToken = lifetimeToken;
        _reopen = reopen;
        _coordinator = new AddAccountFlowCoordinator(host);
        _view = new AddAccountWindowView(window, _coordinator);
        _view.ConfirmRequested += OnConfirmRequested;
        _view.CancelOrCloseRequested += OnCancelOrCloseRequested;
        _view.DoneRequested += OnDoneRequested;
        _host.AttachWindow(window);
        if (_reopen is not null)
        {
            _view.RenderSetupOnly(_reopen);
        }
        else
        {
            _view.RenderState(_coordinator.State);
        }

        _window.Loaded += OnLoaded;
        _window.Closing += OnClosing;
        _window.Closed += OnClosed;
    }

    internal void ApplyState(AddAccountFlowState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (_disposed)
        {
            return;
        }

        if (state.Phase == AddAccountFlowPhase.Closed)
        {
            _closeDeferred = false;
            RequestCloseNow();
            return;
        }

        if (_closeDeferred &&
            state.Phase is not (AddAccountFlowPhase.Loading or
                AddAccountFlowPhase.Checking or AddAccountFlowPhase.Committing))
        {
            _closeDeferred = false;
        }

        _view.RenderState(state);
    }

    internal async Task<AddAccountSubmissionResult> SubmitActiveEditorAsync(
        AddAccountSubmissionConfirmation confirmation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(confirmation);
        if (_disposed ||
            _view.ActiveEditor is not { } editor ||
            editor.ProviderId != confirmation.ProviderId)
        {
            return AddAccountSubmissionResult.NoEligibleTarget(
                "The selected provider changed before submission.");
        }

        if (!editor.HasConsent)
        {
            return AddAccountSubmissionResult.NoEligibleTarget(
                "Consent is required before adding the account.");
        }

        return await _enrollmentFlow
            .SubmitAddAsync(confirmation.ProviderId, editor, cancellationToken)
            .ConfigureAwait(true);
    }

    internal void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _loadedInitialized = false;
        _window.Loaded -= OnLoaded;
        _window.Closing -= OnClosing;
        _window.Closed -= OnClosed;
        _view.ConfirmRequested -= OnConfirmRequested;
        _view.CancelOrCloseRequested -= OnCancelOrCloseRequested;
        _view.DoneRequested -= OnDoneRequested;
        _view.Detach();
        _host.DetachWindow(_window);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_loadedInitialized || _disposed)
        {
            return;
        }

        _loadedInitialized = true;
        if (_reopen is null)
        {
            try
            {
                await _coordinator.InitializeAsync(_lifetimeToken).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
            }
        }

        if (!_disposed)
        {
            _view.ApplyInitialFocusIfNeeded();
        }
    }

    private async void OnConfirmRequested(object? sender, EventArgs e)
    {
        if (_confirmInProgress || _disposed)
        {
            return;
        }

        if (_reopen is not null)
        {
            return;
        }

        var state = _coordinator.State;
        if (state.Phase == AddAccountFlowPhase.ClaudeSetup)
        {
            RequestDismiss();
            return;
        }

        if (state.Phase != AddAccountFlowPhase.Editing || _view.ActiveEditor is null)
        {
            return;
        }

        if (!_view.ValidateActiveEditor())
        {
            return;
        }

        _confirmInProgress = true;
        _view.FreezeActiveEditor();
        try
        {
            var outcome = await _coordinator
                .ConfirmAsync(state.EditorEpoch, _lifetimeToken)
                .ConfigureAwait(true);
            if (outcome is null &&
                !_disposed &&
                _coordinator.State.Phase == AddAccountFlowPhase.Editing)
            {
                _view.RenderState(_coordinator.State);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _confirmInProgress = false;
        }
    }

    private void OnDoneRequested(object? sender, EventArgs e) => RequestDismiss();

    private void OnCancelOrCloseRequested(object? sender, EventArgs e) => RequestDismiss();

    private void RequestDismiss()
    {
        if (_disposed || _allowClose)
        {
            return;
        }

        if (TryDismissOrDefer())
        {
            RequestCloseNow();
        }
    }

    private bool TryDismissOrDefer()
    {
        if (_reopen is not null)
        {
            return true;
        }

        if (_coordinator.State.Phase != AddAccountFlowPhase.Committing &&
            _coordinator.Dismiss())
        {
            return true;
        }

        _closeDeferred = true;
        _view.ShowBusyStatus();
        return false;
    }

    private void RequestCloseNow()
    {
        if (_disposed || _allowClose || _inClosing)
        {
            return;
        }

        _allowClose = true;
        if (_window.IsVisible)
        {
            _window.Close();
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }

        if (_lifetimeToken.IsCancellationRequested || _window.Dispatcher.HasShutdownStarted)
        {
            _allowClose = true;
            return;
        }

        _inClosing = true;
        try
        {
            if (TryDismissOrDefer())
            {
                _allowClose = true;
                return;
            }

            e.Cancel = true;
        }
        finally
        {
            _inClosing = false;
        }
    }

    private void OnClosed(object? sender, EventArgs e) => Dispose();
}
