using System.Windows;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray.Enrollment;

/// <summary>
/// One tray-themed single-column Add account window. Its controller owns coordinator
/// transitions, one mounted editor, and collapsed Details shell state; no
/// provider chooser, Back/Continue step, or side rail exists.
/// </summary>
public partial class AddAccountWindow : Window
{
    private readonly AddAccountWindowController _controller;
    private AddAccountBody? _body;

    internal AddAccountWindow(
        AccountAddFlowHost host,
        AccountManager accountManager,
        CancellationToken lifetimeToken)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(accountManager);
        InitializeComponent();
        DialogWorkArea.AttachCentered(this);
        DialogFocusCues.Attach(this);
        _controller = new AddAccountWindowController(this, host, accountManager, lifetimeToken);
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

    internal void DisposeWindow() => _controller.Dispose();
}
