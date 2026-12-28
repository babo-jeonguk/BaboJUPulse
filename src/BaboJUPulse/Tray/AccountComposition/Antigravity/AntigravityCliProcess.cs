using System.IO;

namespace BaboJUPulse.Tray.AccountComposition.Antigravity;

/// <summary>
/// The bounded result of waiting for the direct child. A native wait failure is distinct
/// from a timeout so the runner can report unverified containment instead of success.
/// </summary>
internal enum AntigravityProcessWaitOutcome
{
    Signaled,
    TimedOut,
    Failed,
}

/// <summary>
/// The bounded result of querying the owned job object. A query failure is distinct from
/// a timeout so the runner can report unverified containment instead of success.
/// </summary>
internal enum AntigravityTreeWaitOutcome
{
    Empty,
    TimedOut,
    Failed,
}

/// <summary>
/// The process operations the runner needs. The production implementation owns the native
/// process, job, and stream handles; tests replace it to exercise arbitration deterministically.
/// The runner must never return success unless every operation completed within its bounds.
/// </summary>
internal interface IAntigravityCliProcess : IAsyncDisposable
{
    Stream StandardOutput { get; }

    Stream StandardError { get; }

    Task<AntigravityProcessWaitOutcome> WaitForExitAsync(TimeSpan timeout);

    Task<AntigravityTreeWaitOutcome> AwaitTreeAsync(TimeSpan timeout);

    bool TerminateTree();

    bool TryGetExitCode(out uint exitCode);
}

/// <summary>
/// The result of attempting to start one owned process. A failed launch reports whether the
/// termination of the partially created process could not be verified.
/// </summary>
internal sealed record AntigravityCliProcessLaunchResult(
    IAntigravityCliProcess? Process,
    bool ContainmentUnverified)
{
    internal static AntigravityCliProcessLaunchResult Launched(IAntigravityCliProcess process) =>
        new(process, ContainmentUnverified: false);

    internal static AntigravityCliProcessLaunchResult Failed(bool containmentUnverified) =>
        new(null, containmentUnverified);
}
