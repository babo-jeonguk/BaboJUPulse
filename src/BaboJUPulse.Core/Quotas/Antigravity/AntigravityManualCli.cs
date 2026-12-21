namespace BaboJUPulse.Core.Quotas.Antigravity;

/// <summary>
/// Why an explicitly selected Antigravity CLI target was rejected without executing it.
/// The values are sanitized classifications; a path, signature blob, and raw metadata do
/// not cross this boundary.
/// </summary>
public enum AntigravityCliRejection
{
    None,
    PathInvalid,
    NotNative,
    WrongArchitecture,
    SignatureInvalid,
    PublisherUntrusted,
    MetadataUnavailable,
    DigestChanged,
}

/// <summary>
/// The non-executing result of inspecting one selected executable. An accepted target
/// carries the exact canonical path, the exact file digest approved for change detection,
/// and optional best-effort version metadata. Eligibility requires only a native Windows
/// x64 image, a trusted publisher signature, and a readable digest; a version resource is
/// descriptive and never required or matched against a fixed release catalog.
/// </summary>
public sealed record AntigravityCliExecutableCheck(
    AntigravityCliRejection Rejection,
    string? CanonicalPath,
    string? ObservedVersion,
    string? Sha256)
{
    public bool IsAccepted =>
        Rejection == AntigravityCliRejection.None &&
        !string.IsNullOrWhiteSpace(CanonicalPath) &&
        !string.IsNullOrWhiteSpace(Sha256);

    public static AntigravityCliExecutableCheck Rejected(AntigravityCliRejection rejection) =>
        new(rejection, null, null, null);
}

/// <summary>
/// A non-executing executable inspection boundary. The Windows implementation verifies
/// the native image, architecture, publisher signature, and exact file digest. Version
/// metadata is optional descriptive data, not an eligibility gate. It must not run
/// <c>--version</c>, <c>--help</c>, a probe invocation, an install, or an update.
/// </summary>
public interface IAntigravityCliExecutableProbe
{
    AntigravityCliExecutableCheck Inspect(string executablePath);
}

/// <summary>
/// Best-effort process-name inspection immediately before a manual attempt. It never
/// reads command lines, conversation storage, credentials, or terminates a process.
/// </summary>
public enum AntigravityProcessPreflightOutcome
{
    Clear,
    ProcessDetected,
    Indeterminate,
}

public interface IAntigravityProcessPreflight
{
    /// <summary>
    /// Checks supported Antigravity process names, including the selected executable's
    /// own file name, immediately before an attempt. It never reads command lines.
    /// </summary>
    AntigravityProcessPreflightOutcome Inspect(string executablePath);
}

/// <summary>
/// The bounded process result. Only standard output is retained for parsing; standard
/// error is never surfaced, logged, or persisted.
/// </summary>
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
    /// <summary>
    /// True when the owned tree could not be confirmed empty after termination or a job
    /// query failed. The source must not claim complete containment in that case.
    /// </summary>
    public bool ContainmentUnverified { get; init; }

    public static AntigravityCliRunResult Failed(AntigravityCliRunOutcome outcome) =>
        new(outcome, ReadOnlyMemory<byte>.Empty);
}

/// <summary>
/// Runs exactly one fixed-argument CLI process. The implementation owns shell disabling,
/// hidden window creation, redirected and bounded streams, strict UTF-8, the 18-second
/// deadline, and the owned process tree. It must never be used for an arbitrary command.
/// </summary>
public interface IAntigravityCliRunner
{
    Task<AntigravityCliRunResult> RunAsync(
        string executablePath,
        CancellationToken cancellationToken);
}
