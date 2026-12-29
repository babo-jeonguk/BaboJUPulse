namespace BaboJUPulse.Core.Providers.Antigravity;

public enum AntigravityCliRejection
{
    None,
    PathInvalid,
    NotNative,
    WrongArchitecture,
    SignatureInvalid,
    PublisherUntrusted,
    MetadataUnavailable,
}

public sealed record AntigravityCliExecutableCheck(
    AntigravityCliRejection Rejection,
    string? CanonicalPath,
    string? ObservedVersion)
{
    public bool IsAccepted =>
        Rejection == AntigravityCliRejection.None &&
        !string.IsNullOrWhiteSpace(CanonicalPath);

    public static AntigravityCliExecutableCheck Rejected(AntigravityCliRejection rejection) =>
        new(rejection, null, null);
}

/// <summary>An implementation must not run the executable, not even with <c>--version</c>.</summary>
public interface IAntigravityCliExecutableProbe
{
    AntigravityCliExecutableCheck Inspect(string executablePath);
}

/// <summary>Standard error must never be shown, logged, or stored.</summary>
public enum AntigravityCliRunOutcome
{
    Success,
    LaunchFailed,
    ExitFailure,
    TimedOut,
    OutputLimitExceeded,
    Cancelled,
    StreamFailure,
    ProcessStateFailure,
}

public sealed record AntigravityCliRunResult(
    AntigravityCliRunOutcome Outcome,
    ReadOnlyMemory<byte> StandardOutput)
{
    /// <summary>True when the owned process tree could not be confirmed empty.</summary>
    public bool ContainmentUnverified { get; init; }

    public static AntigravityCliRunResult Failed(AntigravityCliRunOutcome outcome) =>
        new(outcome, ReadOnlyMemory<byte>.Empty);
}

public interface IAntigravityCliRunner
{
    Task<AntigravityCliRunResult> RunAsync(
        string executablePath,
        CancellationToken cancellationToken);
}
