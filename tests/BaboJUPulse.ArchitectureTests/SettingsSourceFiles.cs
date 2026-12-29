namespace BaboJUPulse.ArchitectureTests;

internal static class SettingsSourceFiles
{
    internal static string ReadInteractionControllers() => string.Concat(
        TrackedFiles.ReadText("src/BaboJUPulse/Tray/SharedUi/DialogAnnouncer.cs"),
        TrackedFiles.ReadText("src/BaboJUPulse/Tray/Settings/SettingsDialogThresholdController.cs"),
        TrackedFiles.ReadText("src/BaboJUPulse/Tray/Settings/SettingsAccountOrderController.cs"),
        TrackedFiles.ReadText("src/BaboJUPulse/Tray/Settings/SettingsDialogLayoutController.cs"));

    internal static string ReadCommandControllers() => string.Concat(
        TrackedFiles.ReadText("src/BaboJUPulse/Tray/Settings/SettingsDialogToggleController.cs"),
        TrackedFiles.ReadText("src/BaboJUPulse/Tray/Settings/SettingsDialogActionController.cs"));
}
