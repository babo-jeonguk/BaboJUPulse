using System.IO;
using BaboJUPulse.Core.Startup;

namespace BaboJUPulse.Tray;

internal static class TrayFailure
{
    internal static bool IsExpectedStorageFailure(Exception exception) =>
        exception is IOException or
            UnauthorizedAccessException or
            InvalidOperationException or
            NotSupportedException or
            System.Security.SecurityException;

    internal static StartupRegistrationSnapshot UnavailableStartupState() =>
        new(
            StartupRegistrationStatus.Unavailable,
            Failure: StartupRegistrationFailure.StorageFailure);
}
