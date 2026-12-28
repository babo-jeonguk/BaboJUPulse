namespace BaboJUPulse.Core.Presentation.Popup;

/// <summary>
/// The real Tray Popup window as <see cref="TrayPopupDismissal"/> needs it: current facts,
/// which are read at each decision and never remembered, and the few actions it can take.
/// </summary>
public interface ITrayPopupWindow
{
    bool IsVisible { get; }

    /// <summary>
    /// Gets a value indicating whether the popup is the app's active window. This can also be true
    /// while another program is in front, so it does not prove that the user sees the focus here.
    /// </summary>
    bool IsActive { get; }

    /// <summary>Gets a value indicating whether one of the app's own dialogs is open or opening.</summary>
    bool HasOwnDialog { get; }

    bool HasManualRead { get; }

    void Show();

    void Activate();

    void Hide();

    void FocusCloseButton();

    /// <summary>Moves keyboard focus into the active popup when it is nowhere inside it.</summary>
    void FocusIfLost();

    /// <summary>Starts the opening guard again from its full length.</summary>
    void StartOpeningGuard();

    void StopOpeningGuard();

    /// <summary>
    /// Queues one <see cref="TrayPopupDismissal.Settle"/> on the dispatcher. Requests that arrive
    /// before it runs are one request.
    /// </summary>
    void PostSettle();
}
