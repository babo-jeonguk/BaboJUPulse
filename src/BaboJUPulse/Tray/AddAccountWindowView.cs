using System.Windows;
using System.Windows.Controls;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

/// <summary>
/// Owns rendering of Add account coordinator state into the shared shell controls and
/// mounts/unmounts the single active editor. It keeps lifecycle, confirmation, and
/// deferred-close decisions in the window controller.
/// </summary>
internal sealed class AddAccountWindowView
{
    private const string BusyMessage = "Adding account…";

    private readonly AddAccountWindow _window;
    private readonly AddAccountBody _body;
    private readonly EnrollmentShell _shell;
    private readonly AddAccountFlowCoordinator _coordinator;
    private readonly AddAccountSelectionView _selection;
    private readonly AddAccountEditorHost _editorHost;
    private readonly AddAccountClaudeSetupView _setupView;
    private bool _initialFocusApplied;
    private bool _setupOnly;

    internal AddAccountWindowView(
        AddAccountWindow window,
        AddAccountFlowCoordinator coordinator)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(coordinator);
        _window = window;
        _body = window.Body;
        _shell = window.Shell;
        _coordinator = coordinator;
        _selection = new AddAccountSelectionView(_body.ProviderListBox, coordinator);
        _editorHost = new AddAccountEditorHost(_shell, _body.EditorHost);
        _setupView = new AddAccountClaudeSetupView(_body);
        EnrollmentShellPresenter.SetHeader(
            _shell,
            "Add account",
            "Add account",
            "Close Add account",
            "Icon.Add");
        _shell.Attach(_window, ResolveInitialFocus);
        _shell.CloseRequested += OnCloseOrCancelRequested;
        _shell.CancelRequested += OnCloseOrCancelRequested;
        _shell.ConfirmRequested += OnConfirmRequested;
        _shell.DoneRequested += OnDoneRequested;
        _editorHost.InputChanged += OnEditorInputChanged;
    }

    internal event EventHandler? ConfirmRequested;

    internal event EventHandler? CancelOrCloseRequested;

    internal event EventHandler? DoneRequested;

    internal IEnrollmentEditor? ActiveEditor => _editorHost.ActiveEditor;

    internal IEnrollmentFeedback Feedback => _shell;

    internal bool ValidateActiveEditor()
    {
        _shell.ClearError();
        if (_editorHost.ActiveEditor is { } editor && editor.Validate(_shell))
        {
            _shell.ClearError();
            return true;
        }

        UpdateEditingFooter(canSubmit: true);
        return false;
    }

    internal void ClearError()
    {
        _shell.ClearError();
        UpdateEditingFooter(canSubmit: true);
    }

    internal void FreezeActiveEditor() => _editorHost.FreezeActiveEditor();

    internal void ShowFeedback(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        _shell.ShowFeedback(message);
    }

    internal void ShowBusyStatus() =>
        EnrollmentShellPresenter.SetStatus(_shell, BusyMessage, EnrollmentStatusTone.Pending);

    internal void RenderState(AddAccountFlowState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        _selection.Sync(state);
        RenderAvailability(state);
        ShowStateFeedback(state);
        switch (state.Phase)
        {
            case AddAccountFlowPhase.Loading:
                RenderLoading();
                break;
            case AddAccountFlowPhase.Editing:
                RenderEditing(state);
                break;
            case AddAccountFlowPhase.Unavailable:
                RenderUnavailable(state);
                break;
            case AddAccountFlowPhase.Checking:
                RenderBusy("Checking availability…");
                break;
            case AddAccountFlowPhase.Committing:
                RenderBusy(BusyMessage);
                break;
            case AddAccountFlowPhase.ClaudeSetup:
                RenderClaudeSetup(state);
                break;
        }
    }

    internal void RenderSetupOnly(ClaudeCodeSetupReopen reopen)
    {
        ArgumentNullException.ThrowIfNull(reopen);
        _setupOnly = true;
        EnrollmentShellPresenter.SetHeader(
            _shell,
            "Finish setup",
            "Finish Claude Code setup",
            "Close setup",
            "Icon.Settings");
        _shell.ClearError();
        _body.LoadingTextBlock.Visibility = Visibility.Collapsed;
        _selection.SetVisible(false);
        _selection.SetEnabled(false);
        _editorHost.SetVisible(false);
        _editorHost.SetEnabled(false);
        _editorHost.Unmount();
        _editorHost.UpdateClaudeDetails();
        var setup = reopen.Setup;
        _setupView.Render(setup, watchNow: false);
        EnrollmentShellPresenter.SetStatus(
            _shell,
            setup.ResolveReopenStatusText(reopen.Alias),
            setup.IsAvailable ? EnrollmentStatusTone.Ready : EnrollmentStatusTone.Pending);
        EnrollmentShellPresenter.SetActions(
            _shell,
            cancelVisible: false,
            confirmVisible: false,
            doneVisible: true);
        EnrollmentShellPresenter.SetDoneEnabled(_shell, true);
    }

    internal void ApplyInitialFocusIfNeeded()
    {
        if (!_window.IsVisible)
        {
            return;
        }

        if (_setupOnly)
        {
            _setupView.StartWatch();
        }

        if (_initialFocusApplied || WindowStateClosed())
        {
            return;
        }

        _initialFocusApplied = true;
        SettingsFocusCues.SuppressForProgrammaticFocus(_window);
        _ = ResolveInitialFocus().Focus();
    }

    internal void Detach()
    {
        _editorHost.InputChanged -= OnEditorInputChanged;
        _editorHost.Unmount();
        _setupView.Clear();
        _selection.Detach();
        _shell.CloseRequested -= OnCloseOrCancelRequested;
        _shell.CancelRequested -= OnCloseOrCancelRequested;
        _shell.ConfirmRequested -= OnConfirmRequested;
        _shell.DoneRequested -= OnDoneRequested;
    }

    private bool WindowStateClosed() =>
        _coordinator.State.Phase == AddAccountFlowPhase.Closed;

    private void RenderAvailability(AddAccountFlowState state)
    {
        var status = state.Availability.StatusMessage;
        _body.AvailabilityNoticeText.Text = status ?? string.Empty;
        _body.AvailabilityNoticeCard.Visibility = string.IsNullOrWhiteSpace(status)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private void ShowStateFeedback(AddAccountFlowState state)
    {
        var feedback = state.Feedback;
        if (!string.IsNullOrWhiteSpace(feedback) &&
            string.Equals(feedback, state.Availability.StatusMessage, StringComparison.Ordinal))
        {
            feedback = null;
        }

        _shell.ShowFeedback(feedback);
    }

    private void RenderLoading()
    {
        _body.LoadingTextBlock.Visibility = Visibility.Visible;
        _selection.SetVisible(false);
        _selection.SetEnabled(false);
        _editorHost.SetVisible(false);
        _editorHost.SetEnabled(false);
        _editorHost.Unmount();
        _editorHost.ClearDetails();
        _setupView.Clear();
        EnrollmentShellPresenter.SetActions(
            _shell,
            cancelVisible: true,
            confirmVisible: true,
            doneVisible: false);
        EnrollmentShellPresenter.SetCancelEnabled(_shell, true);
        EnrollmentShellPresenter.SetConfirmEnabled(_shell, false);
        EnrollmentShellPresenter.SetStatus(_shell, "Loading accounts…", EnrollmentStatusTone.Pending);
    }

    private void RenderEditing(AddAccountFlowState state)
    {
        _body.LoadingTextBlock.Visibility = Visibility.Collapsed;
        _selection.SetVisible(true);
        _selection.SetEnabled(true);
        _editorHost.SetVisible(true);
        _editorHost.SetEnabled(true);
        _setupView.Clear();
        if (state.SelectedProviderId is null)
        {
            _editorHost.Unmount();
            _editorHost.ClearDetails();
            EnrollmentShellPresenter.SetActions(
                _shell,
                cancelVisible: true,
                confirmVisible: true,
                doneVisible: false);
            EnrollmentShellPresenter.SetCancelEnabled(_shell, true);
            EnrollmentShellPresenter.SetConfirmEnabled(_shell, false);
            EnrollmentShellPresenter.SetStatus(
                _shell,
                AddAccountFlowCoordinator.NoProvidersMessage,
                EnrollmentStatusTone.Pending);
            return;
        }

        var remounted = _editorHost.MountForState(state);
        if (remounted && _window.IsLoaded)
        {
            _selection.FocusSelectedTile();
        }

        EnrollmentShellPresenter.SetActions(
            _shell,
            cancelVisible: true,
            confirmVisible: true,
            doneVisible: false);
        EnrollmentShellPresenter.SetCancelEnabled(_shell, true);
        UpdateEditingFooter(canSubmit: true);
    }

    private void RenderUnavailable(AddAccountFlowState state)
    {
        _body.LoadingTextBlock.Visibility = Visibility.Collapsed;
        _selection.SetVisible(true);
        _selection.SetEnabled(true);
        _editorHost.SetVisible(false);
        _editorHost.SetEnabled(false);
        _editorHost.Unmount();
        _editorHost.ClearDetails();
        _setupView.Clear();
        EnrollmentShellPresenter.SetActions(
            _shell,
            cancelVisible: true,
            confirmVisible: true,
            doneVisible: false);
        EnrollmentShellPresenter.SetCancelEnabled(_shell, true);
        EnrollmentShellPresenter.SetConfirmEnabled(_shell, false);
        var caption = state.Availability.StatusMessage ??
            state.Feedback ??
            AddAccountFlowCoordinator.NoProvidersMessage;
        EnrollmentShellPresenter.SetStatus(_shell, caption, EnrollmentStatusTone.Pending);
    }

    private void RenderBusy(string caption)
    {
        _body.LoadingTextBlock.Visibility = Visibility.Collapsed;
        _selection.SetVisible(true);
        _selection.SetEnabled(false);
        _editorHost.SetVisible(true);
        _editorHost.SetEnabled(false);
        _editorHost.FreezeActiveEditor();
        _setupView.Clear();
        EnrollmentShellPresenter.SetActions(
            _shell,
            cancelVisible: true,
            confirmVisible: true,
            doneVisible: false);
        EnrollmentShellPresenter.SetCancelEnabled(_shell, true);
        EnrollmentShellPresenter.SetConfirmEnabled(_shell, false);
        EnrollmentShellPresenter.SetStatus(_shell, caption, EnrollmentStatusTone.Pending);
    }

    private void RenderClaudeSetup(AddAccountFlowState state)
    {
        _body.LoadingTextBlock.Visibility = Visibility.Collapsed;
        _selection.SetVisible(false);
        _selection.SetEnabled(false);
        _editorHost.SetVisible(false);
        _editorHost.SetEnabled(false);
        _editorHost.Unmount();
        _editorHost.UpdateClaudeDetails(state);
        var setup = state.ClaudeSetup ?? ClaudeCodeSetupPresentation.Unavailable;
        _setupView.Render(setup);
        EnrollmentShellPresenter.SetStatus(
            _shell,
            setup.IsAvailable ? "Account added" : setup.UnavailableMessage,
            setup.IsAvailable ? EnrollmentStatusTone.Ready : EnrollmentStatusTone.Pending);
        EnrollmentShellPresenter.SetActions(
            _shell,
            cancelVisible: false,
            confirmVisible: false,
            doneVisible: true);
        EnrollmentShellPresenter.SetDoneEnabled(_shell, true);
    }

    private void OnEditorInputChanged(object? sender, EventArgs e)
    {
        if (WindowStateClosed() || _coordinator.State.Phase != AddAccountFlowPhase.Editing)
        {
            return;
        }

        _shell.ClearError();
        UpdateEditingFooter(canSubmit: true);
    }

    private void UpdateEditingFooter(bool canSubmit) =>
        EnrollmentShellPresenter.ApplyReadiness(
            _shell,
            _shell.HasError,
            _editorHost.HasRequiredFields,
            _editorHost.HasConsent,
            isRebind: false,
            canSubmit);

    private FrameworkElement ResolveInitialFocus()
    {
        if (_setupOnly || _coordinator.State.Phase == AddAccountFlowPhase.ClaudeSetup)
        {
            return _shell.DoneButton;
        }

        if (_coordinator.State.Phase == AddAccountFlowPhase.Loading)
        {
            return _shell.CancelButton;
        }

        return _selection.ResolveFocusTarget();
    }

    private void OnCloseOrCancelRequested(object? sender, EventArgs e) =>
        CancelOrCloseRequested?.Invoke(this, EventArgs.Empty);

    private void OnConfirmRequested(object? sender, EventArgs e) =>
        ConfirmRequested?.Invoke(this, EventArgs.Empty);

    private void OnDoneRequested(object? sender, EventArgs e) =>
        DoneRequested?.Invoke(this, EventArgs.Empty);
}
