namespace BaboJUPulse.Core.Presentation.Settings;

public enum SettingsCloseIntent
{
    WindowDismiss,
    ExplicitCancel,
    Shutdown,
}

public enum SettingsCloseDecision
{
    Block,
    Close,
    ConfirmDiscard,
}

public static class SettingsClosePolicy
{
    public static SettingsCloseDecision Decide(
        SettingsCloseIntent intent,
        bool isDirty,
        bool isBusy,
        bool isConfirming) =>
        intent switch
        {
            SettingsCloseIntent.Shutdown => SettingsCloseDecision.Close,
            SettingsCloseIntent.ExplicitCancel => isBusy || isConfirming
                ? SettingsCloseDecision.Block
                : SettingsCloseDecision.Close,
            SettingsCloseIntent.WindowDismiss => isBusy || isConfirming
                ? SettingsCloseDecision.Block
                : isDirty
                    ? SettingsCloseDecision.ConfirmDiscard
                    : SettingsCloseDecision.Close,
            _ => throw new ArgumentOutOfRangeException(nameof(intent)),
        };
}
