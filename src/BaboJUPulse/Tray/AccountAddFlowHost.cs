using System.Windows;
using BaboJUPulse.Accounts;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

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
    private readonly ProviderEnrollmentFlow _enrollmentFlow;
    private readonly Action<Window> _attachDialogTheme;
    private AddAccountWindow? _activeWindow;
    private bool _activeInvocation;
    private string? _reportedReadOnlyMessage;

    internal AccountAddFlowHost(
        AccountManager accountManager,
        Window owner,
        Action<string> showAccountCollectionNotice,
        ProviderEnrollmentFlow enrollmentFlow,
        Action<Window> attachDialogTheme)
    {
        ArgumentNullException.ThrowIfNull(accountManager);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(showAccountCollectionNotice);
        ArgumentNullException.ThrowIfNull(enrollmentFlow);
        ArgumentNullException.ThrowIfNull(attachDialogTheme);

        _accountManager = accountManager;
        _owner = owner;
        _showAccountCollectionNotice = showAccountCollectionNotice;
        _enrollmentFlow = enrollmentFlow;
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
            var window = new AddAccountWindow(this, _enrollmentFlow, linked.Token)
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
            _activeWindow = null;
            _activeInvocation = false;
        }
    }

    internal async Task RunSetupAsync(
        ClaudeCodeSetupReopen reopen,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reopen);
        if (_activeInvocation)
        {
            return;
        }

        _activeInvocation = true;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var window = new AddAccountWindow(this, _enrollmentFlow, linked.Token, reopen)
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
            _activeWindow = null;
            _activeInvocation = false;
        }
    }

    internal void AttachWindow(AddAccountWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        _activeWindow = window;
    }

    internal void DetachWindow(AddAccountWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (ReferenceEquals(_activeWindow, window))
        {
            _activeWindow = null;
        }
    }

    public async Task<AddAccountAvailability> GetAvailabilityAsync(
        CancellationToken cancellationToken) =>
        await _accountManager
            .GetAddAccountAvailabilityAsync(cancellationToken)
            .ConfigureAwait(true);

    public async Task<AddAccountSubmissionResult> SubmitAsync(
        AddAccountSubmissionConfirmation confirmation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(confirmation);
        if (_activeWindow is not { } window)
        {
            return AddAccountSubmissionResult.NoEligibleTarget(
                "The Add account window is not active.");
        }

        return await window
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

        _activeWindow?.ApplyState(state);
    }
}
