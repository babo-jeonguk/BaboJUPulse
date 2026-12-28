namespace BaboJUPulse.Core.Presentation.Settings;

internal static class SettingsFailure
{
    internal static bool IsExpectedStorageFailure(Exception exception) =>
        exception is IOException or
            UnauthorizedAccessException or
            InvalidOperationException or
            NotSupportedException or
            System.Security.SecurityException;
}
