namespace BaboJUPulse.Core.Presentation.Popup;

/// <summary>The members are read at each decision and never remembered.</summary>
public interface ITrayPopupWindow
{
    bool IsVisible { get; }

    /// <summary>
    /// Can also be true while another program is in front, so it does not prove that the user sees the
    /// focus here.
    /// </summary>
    bool IsActive { get; }

    bool HasOwnDialog { get; }

    bool HasManualRead { get; }

    void Show();

    void Activate();

    void Hide();

    void FocusCloseButton();

    /// <summary>Does nothing when the focus is already inside the popup.</summary>
    void FocusIfLost();

    void StartOpeningGuard();

    void StopOpeningGuard();

    /// <summary>
    /// Queues one <see cref="TrayPopupDismissal.Settle"/> on the dispatcher. Requests that arrive
    /// before it runs are one request.
    /// </summary>
    void PostSettle();
}
