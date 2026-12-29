namespace BaboJUPulse.Core.SharedDomain.Startup;

/// <summary>
/// The result of a read-only registry inspection. <see cref="Missing"/> is not an error;
/// <see cref="Malformed"/> means a value exists but cannot be interpreted as the expected
/// string command, and <see cref="Unavailable"/> means the state could not be observed.
/// </summary>
public enum StartupRegistrationStoreReadStatus
{
    Missing,
    Present,
    Malformed,
    Unavailable,
}

/// <summary>
/// A read-only observation from the platform registry boundary. The store never creates
/// or modifies a key during a read.
/// </summary>
public sealed record StartupRegistrationStoreReadResult(
    StartupRegistrationStoreReadStatus Status,
    string? Value = null,
    StartupRegistrationFailure? Failure = null);

/// <summary>
/// The outcome of one explicit registry mutation. A successful result means the platform
/// call reported success; it is not a verification that the final observed state matches
/// the requested state.
/// </summary>
public sealed record StartupRegistrationStoreMutationResult(
    bool IsSuccess,
    StartupRegistrationFailure? Failure = null);

/// <summary>
/// The narrow platform boundary for the current-user **Startup Registration**. The
/// contract exposes only read, write, and delete of the product-owned value. It does not
/// expose another application's entries, undocumented startup approval data, policy
/// configuration, or command execution.
/// </summary>
public interface IStartupRegistrationStore
{
    Task<StartupRegistrationStoreReadResult> ReadAsync(CancellationToken cancellationToken);

    Task<StartupRegistrationStoreMutationResult> WriteAsync(
        string commandLine,
        CancellationToken cancellationToken);

    Task<StartupRegistrationStoreMutationResult> DeleteAsync(CancellationToken cancellationToken);
}
