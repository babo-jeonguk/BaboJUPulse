namespace BaboJUPulse.Core.SharedDomain.Startup;

public enum StartupRegistrationStatus
{
    Absent,

    /// <summary>The product-owned value exactly matches the current executable command.</summary>
    Registered,

    /// <summary>
    /// The value names another BaboJUPulse executable path, for example after a move or an upgrade.
    /// </summary>
    Stale,

    /// <summary>
    /// The value is malformed, has another kind, or does not name a BaboJUPulse executable. It is never
    /// repaired or deleted.
    /// </summary>
    Conflicting,

    Unavailable,
}

public enum StartupRegistrationFailure
{
    AccessDenied,
    UnsupportedPlatform,
    StorageFailure,
    ExecutableUnavailable,
}

/// <summary><see cref="ObservedCommand"/> is raw registry content and never reaches a message.</summary>
public sealed record StartupRegistrationSnapshot(
    StartupRegistrationStatus Status,
    string? ObservedCommand = null,
    StartupRegistrationFailure? Failure = null);
