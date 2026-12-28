using BaboJUPulse.Core.Presentation.Popup;

namespace BaboJUPulse.Core.Tests;

/// <summary>
/// Behaves like the real WPF window and raises events in the order measured on Windows: a
/// dialog disables the popup, takes activation, and only then enters its modal loop. Closing
/// enables the popup, usually activates it, and only then leaves the loop. It knows nothing
/// about how <see cref="TrayPopupDismissal"/> decides.
/// </summary>
internal sealed class FakeTrayPopupWindow : ITrayPopupWindow
{
    private int _dialogs;
    private bool _disabled;
    private bool _modalLoop;

    internal FakeTrayPopupWindow()
    {
        Dismissal = new TrayPopupDismissal(this);
    }

    internal TrayPopupDismissal Dismissal { get; }

    public bool IsVisible { get; private set; }

    public bool IsActive { get; private set; }

    public bool HasOwnDialog => _disabled || _modalLoop;

    public bool HasManualRead { get; private set; }

    internal Func<bool> ActivationSucceeds { get; set; } = () => true;

    /// <summary>Gets or sets a call that arrives while the window is created but not yet visible.</summary>
    internal Action? BeforeVisible { get; set; }

    internal Action? DuringShow { get; set; }

    internal int Activations { get; private set; }

    internal bool FocusedCloseButton { get; private set; }

    internal bool KeyboardFocusInside { get; set; } = true;

    internal bool IsGuardRunning { get; private set; }

    internal bool IsSettlePosted { get; private set; }

    public void Show()
    {
        Assert.False(Dismissal.IsExiting, "The popup was shown during exit.");
        BeforeVisible?.Invoke();
        IsVisible = true;
        FocusedCloseButton = false;
        IsActive = ActivationSucceeds();
        DuringShow?.Invoke();
    }

    public void Activate()
    {
        Activations++;
        Assert.True(IsVisible, "A hidden popup was activated.");
        Assert.False(HasOwnDialog, "The popup was activated under its own dialog.");
        Assert.False(Dismissal.IsExiting, "The popup was activated during exit.");
        IsActive = IsActive || ActivationSucceeds();
    }

    public void Hide()
    {
        IsVisible = false;
        LoseActivation(pointerDown: false);
    }

    public void FocusCloseButton()
    {
        Assert.True(IsActive);
        FocusedCloseButton = true;
    }

    public void FocusIfLost() => KeyboardFocusInside = true;

    public void StartOpeningGuard() => IsGuardRunning = true;

    public void StopOpeningGuard() => IsGuardRunning = false;

    public void PostSettle() => IsSettlePosted = true;

    internal static FakeTrayPopupWindow Settled()
    {
        var window = Opened();
        window.EndGuard();
        window.Pump();
        Assert.True(window.IsVisible && window.IsActive);
        return window;
    }

    /// <summary>A popup inside its opening guard, with later activations counted from zero.</summary>
    internal static FakeTrayPopupWindow Opened()
    {
        var window = new FakeTrayPopupWindow();
        window.Dismissal.Open();
        window.Activations = 0;
        return window;
    }

    internal void EndGuard()
    {
        if (IsGuardRunning)
        {
            Dismissal.EndOpeningGuard();
        }
    }

    /// <summary>Runs a queued decision, as the dispatcher does inside or outside a modal loop.</summary>
    internal void Pump()
    {
        if (IsSettlePosted)
        {
            IsSettlePosted = false;
            Dismissal.Settle();
        }
    }

    internal void LoseActivation(bool pointerDown)
    {
        if (IsActive)
        {
            IsActive = false;
            Dismissal.OnDeactivated(pointerDown);
        }
    }

    internal void GainActivation()
    {
        if (IsVisible && !HasOwnDialog)
        {
            IsActive = true;
        }
    }

    internal void SetManualRead(bool running)
    {
        HasManualRead = running;
        Dismissal.RequestSettle();
    }

    internal void OpenDialog(bool pointerDown = false)
    {
        _dialogs++;
        if (_dialogs == 1)
        {
            DisableForDialog();
            LoseActivation(pointerDown);
            _modalLoop = true;
        }
    }

    internal void CloseDialog(bool ownerReactivated)
    {
        _dialogs--;
        if (_dialogs > 0)
        {
            return;
        }

        EnableAfterDialog(ownerReactivated);
        _modalLoop = false;
        Dismissal.RequestSettle();
    }

    /// <summary>A dialog that closes while it is still being shown never enters its modal loop.</summary>
    internal void OpenDialogThatClosesAtOnce(bool ownerReactivated, bool pumpsWhileOpen = false)
    {
        DisableForDialog();
        LoseActivation(pointerDown: false);
        if (pumpsWhileOpen)
        {
            Pump();
        }

        EnableAfterDialog(ownerReactivated);
    }

    private void DisableForDialog()
    {
        _disabled = true;
        Dismissal.RequestSettle();
    }

    private void EnableAfterDialog(bool ownerReactivated)
    {
        _disabled = false;
        Dismissal.RequestSettle();
        if (ownerReactivated && IsVisible)
        {
            IsActive = true;
        }
    }
}
