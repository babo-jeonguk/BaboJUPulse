using System.Windows;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

/// <summary>
/// One tray-themed single-column Add account window. Its controller owns coordinator
/// transitions, one mounted editor, collapsed Details shell state, and in-window Claude
/// Code setup; no provider chooser, Back/Continue step, or side rail exists.
/// </summary>
public partial class AddAccountWindow : Window
{
    private readonly AddAccountWindowController _controller;
    private AddAccountBody? _body;

    internal AddAccountWindow(
        AccountAddFlowHost host,
        ProviderEnrollmentFlow enrollmentFlow,
        CancellationToken lifetimeToken,
        ClaudeCodeSetupReopen? reopen = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(enrollmentFlow);
        InitializeComponent();
        DialogWorkArea.AttachCentered(this);
        SettingsFocusCues.Attach(this);
        _controller = new AddAccountWindowController(this, host, enrollmentFlow, lifetimeToken, reopen);
    }

    internal AddAccountBody Body
    {
        get
        {
            if (_body is not null)
            {
                return _body;
            }

            _body = new AddAccountBody();
            Shell.SetBody(_body);
            return _body;
        }
    }

    internal void ApplyState(AddAccountFlowState state) => _controller.ApplyState(state);

    internal Task<AddAccountSubmissionResult> SubmitActiveEditorAsync(
        AddAccountSubmissionConfirmation confirmation,
        CancellationToken cancellationToken) =>
        _controller.SubmitActiveEditorAsync(confirmation, cancellationToken);

    internal void DisposeWindow() => _controller.Dispose();
}
