namespace BaboJUPulse.Core.SharedDomain.Startup;

/// <summary>
/// The observed state of the app's current-user **Startup Registration**. A matching
/// entry means registered, not that Windows will actually launch the app: Windows may
/// delay or disable startup apps, and a user or policy can override the Run entry.
/// </summary>
public enum StartupRegistrationStatus
{
    /// <summary>No product-owned value exists in the current-user Run key.</summary>
    Absent,

    /// <summary>The product-owned value exactly matches the current executable command.</summary>
    Registered,

    /// <summary>
    /// The product-owned value names a different BaboJUPulse executable path, typically
    /// after the executable was moved, copied, or upgraded.
    /// </summary>
    Stale,

    /// <summary>
    /// The product-owned value exists but is malformed, uses an unexpected registry value
    /// kind, or names an executable that is not a recognized BaboJUPulse apphost. It is
    /// preserved and is not eligible for automatic repair or deletion.
    /// </summary>
    Conflicting,

    /// <summary>The registration could not be read or is not supported in this environment.</summary>
    Unavailable,
}

/// <summary>
/// A sanitized reason for an unavailable startup registration operation. The UI may show
/// this category but must not surface raw registry content or exception text.
/// </summary>
public enum StartupRegistrationFailure
{
    AccessDenied,
    UnsupportedPlatform,
    StorageFailure,
    ExecutableUnavailable,
}

/// <summary>
/// One read-only observation of the current-user startup registration.
/// <see cref="ObservedCommand"/> is local registry content used only to classify the
/// observed state; it is not published in user-facing messages.
/// </summary>
public sealed record StartupRegistrationSnapshot(
    StartupRegistrationStatus Status,
    string? ObservedCommand = null,
    StartupRegistrationFailure? Failure = null);
