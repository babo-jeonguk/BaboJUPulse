namespace BaboJUPulse.Core.Presentation;

public enum TrayPopupDeactivationAction
{
    Ignore,
    Hide,
    HoldForModal,
    HoldForManualRead,
}

public readonly record struct TrayPopupDeactivationInput(
    bool ExitRequested,
    bool PopupVisible,
    bool WasActivated,
    bool CanDismissOnDeactivate,
    bool OwnModalOpen,
    bool ExplicitManualReadRunning,
    bool PointerButtonDown);

/// <summary>
/// Pure decisions for Tray Popup deactivation, modal restoration, manual-read hold, and
/// the activation guard. The WPF host supplies window state and performs the action.
/// </summary>
public static class TrayPopupDismissalPolicy
{
    public static TrayPopupDeactivationAction DecideDeactivation(TrayPopupDeactivationInput input)
    {
        if (input.ExitRequested ||
            !input.PopupVisible ||
            !input.WasActivated)
        {
            return TrayPopupDeactivationAction.Ignore;
        }

        if (input.OwnModalOpen)
        {
            return TrayPopupDeactivationAction.HoldForModal;
        }

        if (input.PointerButtonDown)
        {
            return TrayPopupDeactivationAction.Hide;
        }

        if (input.ExplicitManualReadRunning)
        {
            return TrayPopupDeactivationAction.HoldForManualRead;
        }

        if (!input.CanDismissOnDeactivate)
        {
            return TrayPopupDeactivationAction.Ignore;
        }

        return TrayPopupDeactivationAction.Hide;
    }

    public static bool ShouldHideAfterManualRead(
        bool heldForManualRead,
        bool exitRequested,
        bool popupVisible,
        bool popupActive,
        bool ownModalOpen) =>
        heldForManualRead &&
        !exitRequested &&
        popupVisible &&
        !popupActive &&
        !ownModalOpen;

    public static bool ShouldActivateOnGuardTick(
        bool popupVisible,
        bool popupActive,
        bool exitRequested,
        bool ownModalOpen,
        bool pendingModalRestore,
        bool heldForManualRead) =>
        popupVisible &&
        !popupActive &&
        !exitRequested &&
        !ownModalOpen &&
        !pendingModalRestore &&
        !heldForManualRead;

    public static TrayPopupDeactivationAction DecideAfterGuardActivationAttempt(
        bool popupVisible,
        bool popupActive,
        bool exitRequested,
        bool ownModalOpen,
        bool explicitManualReadRunning)
    {
        if (!popupVisible || popupActive || exitRequested)
        {
            return TrayPopupDeactivationAction.Ignore;
        }

        if (ownModalOpen)
        {
            return TrayPopupDeactivationAction.HoldForModal;
        }

        return explicitManualReadRunning
            ? TrayPopupDeactivationAction.HoldForManualRead
            : TrayPopupDeactivationAction.Hide;
    }

    public static bool ShouldScheduleModalRestore(
        bool exitRequested,
        bool popupVisible) =>
        !exitRequested && popupVisible;

    public static bool ShouldRestoreAfterModalClose(
        bool exitRequested,
        bool popupVisible,
        bool ownModalOpen) =>
        !exitRequested && popupVisible && !ownModalOpen;

    public static bool ShouldHideAfterFailedModalRestore(
        bool exitRequested,
        bool popupVisible,
        bool popupActive,
        bool ownModalOpen) =>
        !exitRequested && popupVisible && !popupActive && !ownModalOpen;
}
