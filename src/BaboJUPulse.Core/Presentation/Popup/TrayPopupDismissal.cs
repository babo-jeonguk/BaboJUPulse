namespace BaboJUPulse.Core.Presentation.Popup;

/// <summary>
/// Remembers only that the popup is opening or that the app is exiting. The rest is read from the
/// window at each decision, so a late, repeated, or missing event cannot leave a wrong state.
/// Dispatcher-confined.
/// </summary>
public sealed class TrayPopupDismissal
{
    private readonly ITrayPopupWindow _window;
    private bool _opening;

    public TrayPopupDismissal(ITrayPopupWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        _window = window;
    }

    /// <summary>
    /// Gets a value indicating whether exit has started. The popup is then hidden and never opens
    /// again, so no other decision has to ask for this.
    /// </summary>
    public bool IsExiting { get; private set; }

    /// <summary>Gets a value indicating whether nothing keeps a visible, inactive popup open.</summary>
    private bool IsIdle => CanActivate && !_window.HasManualRead;

    private bool CanActivate => CanTakeFocus && !_window.IsActive;

    private bool CanTakeFocus => _window.IsVisible && !_window.HasOwnDialog;

    /// <summary>
    /// Always asks for activation, because a window can report itself active while another program is
    /// in front.
    /// </summary>
    public void Open()
    {
        if (IsExiting || _window.HasOwnDialog)
        {
            return;
        }

        if (_window.IsVisible)
        {
            ActivateOnce();
            return;
        }

        _opening = true;
        try
        {
            _window.Show();
        }
        finally
        {
            if (IsExiting)
            {
                // Exit can start while the window is created and not visible yet.
                Hide();
            }
            else if (_opening)
            {
                _window.StartOpeningGuard();
            }
        }

        if (_opening && CanTakeFocus)
        {
            _window.Activate();
        }

        if (_opening && _window.IsActive && !_window.HasOwnDialog)
        {
            _window.FocusCloseButton();
        }
    }

    /// <summary>
    /// A popup that is not active by then gets one more activation, and closes if that fails.
    /// </summary>
    public void EndOpeningGuard()
    {
        _window.StopOpeningGuard();
        if (!_opening)
        {
            return;
        }

        _opening = false;
        if (IsIdle)
        {
            ActivateOnce();
        }
    }

    /// <summary>
    /// A pointer press outside closes at once. Any other loss is judged by <see cref="Settle"/>.
    /// </summary>
    public void OnDeactivated(bool pointerDown)
    {
        if (pointerDown && CanActivate)
        {
            Hide();
            return;
        }

        RequestSettle();
    }

    /// <summary>Call this when an own dialog or a manual read changed.</summary>
    public void RequestSettle()
    {
        if (!_window.IsVisible)
        {
            return;
        }

        // Once a dialog or a read holds the inactive popup, the opening may no longer take focus.
        if (_opening && !_window.IsActive && (_window.HasOwnDialog || _window.HasManualRead))
        {
            _opening = false;
            _window.StopOpeningGuard();
        }

        _window.PostSettle();
    }

    public void Settle()
    {
        if (_opening)
        {
            return;
        }

        if (IsIdle)
        {
            Hide();
            return;
        }

        if (_window.IsVisible && _window.IsActive && !_window.HasOwnDialog)
        {
            _window.FocusIfLost();
        }
    }

    public void Dismiss()
    {
        if (_window.IsVisible)
        {
            Hide();
        }
    }

    public void BeginExit()
    {
        IsExiting = true;
        Dismiss();
    }

    private void ActivateOnce()
    {
        _window.Activate();
        RequestSettle();
    }

    private void Hide()
    {
        _opening = false;
        _window.StopOpeningGuard();
        _window.Hide();
    }
}
