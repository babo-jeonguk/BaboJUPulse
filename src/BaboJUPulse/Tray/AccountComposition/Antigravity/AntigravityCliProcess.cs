using System.IO;

namespace BaboJUPulse.Tray.AccountComposition.Antigravity;

internal enum AntigravityProcessWaitOutcome
{
    Signaled,
    TimedOut,
    Failed,
}

internal enum AntigravityTreeWaitOutcome
{
    Empty,
    TimedOut,
    Failed,
}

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
/// After a failed launch, true when the end of the partially created process could not be confirmed.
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
