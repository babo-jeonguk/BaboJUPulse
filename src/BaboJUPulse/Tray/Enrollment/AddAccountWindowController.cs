using System.ComponentModel;
using System.Windows;
using BaboJUPulse.Core.Presentation.Enrollment;
using BaboJUPulse.Core.SharedDomain.Accounts;

namespace BaboJUPulse.Tray.Enrollment;

/// <summary>
/// Owns one Add account invocation: initialization, explicit confirmation, native close,
/// teardown, and stale UI suppression after the window closes. The flow decides whether a
/// dismissal is accepted.
/// </summary>
internal sealed class AddAccountWindowController
{
    private readonly AddAccountWindow _window;
    private readonly AccountAddFlowHost _host;
    private readonly AccountManager _accountManager;
    private readonly CancellationToken _lifetimeToken;
    private readonly AddAccountFlowCoordinator _coordinator;
    private readonly AddAccountWindowView _view;
    private bool _loadedInitialized;
    private bool _inClosing;
    private bool _allowClose;
    private bool _confirmInProgress;
    private bool _disposed;

    internal AddAccountWindowController(
        AddAccountWindow window,
        AccountAddFlowHost host,
        AccountManager accountManager,
        CancellationToken lifetimeToken)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(accountManager);
        _window = window;
        _host = host;
        _accountManager = accountManager;
        _lifetimeToken = lifetimeToken;
        _coordinator = new AddAccountFlowCoordinator(host);
        _view = new AddAccountWindowView(window, _coordinator);
        _view.ConfirmRequested += OnConfirmRequested;
        _view.CancelOrCloseRequested += OnCancelOrCloseRequested;
        _host.AttachController(this);
        _view.RenderState(_coordinator.State);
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
            RequestCloseNow();
            return;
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

        return await AddAccountSubmission.RunAsync(
            _accountManager,
            editor.ProviderId,
            editor.Input,
            editor.KeySource,
            editor.HandleSubmissionFailure,
            cancellationToken).ConfigureAwait(true);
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
        _view.Detach();
        _host.DetachController(this);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_loadedInitialized || _disposed)
        {
            return;
        }

        _loadedInitialized = true;
        try
        {
            await _coordinator.InitializeAsync(_lifetimeToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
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

        var state = _coordinator.State;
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

    private void OnCancelOrCloseRequested(object? sender, EventArgs e) => RequestDismiss();

    private void RequestDismiss()
    {
        if (_disposed || _allowClose)
        {
            return;
        }

        if (TryDismiss())
        {
            RequestCloseNow();
        }
    }

    private bool TryDismiss()
    {
        if (_coordinator.Dismiss())
        {
            return true;
        }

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
            if (TryDismiss())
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
