namespace BaboJUPulse.ArchitectureTests;

/// <summary>
/// The controllers of the Settings window, for checks that no controller may contain a text or
/// that all of them together contain it an exact number of times.
/// </summary>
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
