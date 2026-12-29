using System.Windows;
using BaboJUPulse.Core.Presentation.Enrollment;
using BaboJUPulse.Core.SharedDomain.Accounts;

namespace BaboJUPulse.Tray.Enrollment;

/// <summary>
/// WPF adapter for one Add account invocation. It owns the single modal window lifetime,
/// gates a second Add request while an invocation is active, projects availability and
/// handles read-only tray notices, and routes confirmations only to the active editor.
/// </summary>
internal sealed class AccountAddFlowHost : IAddAccountFlowHost
{
    private readonly AccountManager _accountManager;
    private readonly Window _owner;
    private readonly Action<string> _showAccountCollectionNotice;
    private readonly Action<Window> _attachDialogTheme;
    private AddAccountWindowController? _activeController;
    private bool _activeInvocation;
    private string? _reportedReadOnlyMessage;

    internal AccountAddFlowHost(
        AccountManager accountManager,
        Window owner,
        Action<string> showAccountCollectionNotice,
        Action<Window> attachDialogTheme)
    {
        ArgumentNullException.ThrowIfNull(accountManager);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(showAccountCollectionNotice);
        ArgumentNullException.ThrowIfNull(attachDialogTheme);

        _accountManager = accountManager;
        _owner = owner;
        _showAccountCollectionNotice = showAccountCollectionNotice;
        _attachDialogTheme = attachDialogTheme;
    }

    internal async Task RunAsync(CancellationToken cancellationToken)
    {
        if (_activeInvocation)
        {
            return;
        }

        _activeInvocation = true;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            _reportedReadOnlyMessage = null;
            var window = new AddAccountWindow(
                this,
                _accountManager,
                linked.Token)
            {
                Owner = _owner,
            };
            try
            {
                _attachDialogTheme(window);
                window.ShowDialog();
            }
            finally
            {
                window.DisposeWindow();
            }
        }
        finally
        {
            await linked.CancelAsync().ConfigureAwait(true);
            _activeController = null;
            _activeInvocation = false;
        }
    }

    internal void AttachController(AddAccountWindowController controller)
    {
        ArgumentNullException.ThrowIfNull(controller);
        _activeController = controller;
    }

    internal void DetachController(AddAccountWindowController controller)
    {
        ArgumentNullException.ThrowIfNull(controller);
        if (ReferenceEquals(_activeController, controller))
        {
            _activeController = null;
        }
    }

    public async Task<AddAccountAvailability> GetAvailabilityAsync(
        CancellationToken cancellationToken) =>
        await AddAccountAvailabilityProjector
            .ReadAsync(_accountManager, cancellationToken)
            .ConfigureAwait(true);

    public async Task<AddAccountSubmissionResult> SubmitAsync(
        AddAccountSubmissionConfirmation confirmation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(confirmation);
        if (_activeController is not { } controller)
        {
            return AddAccountSubmissionResult.NoEligibleTarget(
                "The Add account window is not active.");
        }

        return await controller
            .SubmitActiveEditorAsync(confirmation, cancellationToken)
            .ConfigureAwait(true);
    }

    public void ApplyState(AddAccountFlowState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!_activeInvocation)
        {
            return;
        }

        var status = state.Availability.StatusMessage;
        if (state.Availability.IsReadOnlyCollection &&
            !string.IsNullOrWhiteSpace(status) &&
            !string.Equals(_reportedReadOnlyMessage, status, StringComparison.Ordinal))
        {
            _reportedReadOnlyMessage = status;
            _showAccountCollectionNotice(status);
        }

        _activeController?.ApplyState(state);
    }
}
