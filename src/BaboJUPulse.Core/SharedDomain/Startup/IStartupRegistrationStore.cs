namespace BaboJUPulse.Core.SharedDomain.Startup;

/// <summary>
/// <see cref="Missing"/> is not an error. <see cref="Malformed"/> means that a value exists but is not
/// the expected string.
/// </summary>
public enum StartupRegistrationStoreReadStatus
{
    Missing,
    Present,
    Malformed,
    Unavailable,
}

public sealed record StartupRegistrationStoreReadResult(
    StartupRegistrationStoreReadStatus Status,
    string? Value = null,
    StartupRegistrationFailure? Failure = null);

/// <summary>Success is the report of the platform call, not a verified final state.</summary>
public sealed record StartupRegistrationStoreMutationResult(
    bool IsSuccess,
    StartupRegistrationFailure? Failure = null);

public interface IStartupRegistrationStore
{
    Task<StartupRegistrationStoreReadResult> ReadAsync(CancellationToken cancellationToken);

    Task<StartupRegistrationStoreMutationResult> WriteAsync(
        string commandLine,
        CancellationToken cancellationToken);

    Task<StartupRegistrationStoreMutationResult> DeleteAsync(CancellationToken cancellationToken);
}
