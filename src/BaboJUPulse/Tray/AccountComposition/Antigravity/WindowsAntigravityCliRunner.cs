using System.IO;
using BaboJUPulse.Core.Providers.Antigravity;

namespace BaboJUPulse.Tray.AccountComposition.Antigravity;

/// <summary>
/// Runs exactly one fixed-argument Antigravity CLI process. The process launcher owns the
/// suspended launch, job object, and hidden redirected streams. This type enforces the
/// 18-second acquisition deadline, the 1 MiB per-stream bound, concurrent draining, and
/// awaited tree termination. Success requires a natural tree completion and a clean stream
/// drain within that single deadline; forced termination is always a failure.
/// </summary>
internal sealed class WindowsAntigravityCliRunner : IAntigravityCliRunner
{
    internal const int MaximumStreamBytes = 1024 * 1024;
    internal static readonly TimeSpan Deadline = TimeSpan.FromSeconds(18);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan TreeTerminationGrace = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan StreamDrainGrace = TimeSpan.FromSeconds(2);

    private readonly Func<string, AntigravityCliProcessLaunchResult> _start;
    private readonly TimeSpan _deadline;
    private readonly bool _requireWindows;

    public WindowsAntigravityCliRunner()
        : this(StartProduction, Deadline, requireWindows: true)
    {
    }

    internal WindowsAntigravityCliRunner(
        Func<string, AntigravityCliProcessLaunchResult> start,
        TimeSpan deadline,
        bool requireWindows)
    {
        _start = start;
        _deadline = deadline;
        _requireWindows = requireWindows;
    }

    public async Task<AntigravityCliRunResult> RunAsync(
        string executablePath,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        if (_requireWindows && !OperatingSystem.IsWindows())
        {
            return AntigravityCliRunResult.Failed(AntigravityCliRunOutcome.LaunchFailed);
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return AntigravityCliRunResult.Failed(AntigravityCliRunOutcome.Cancelled);
        }

        var launch = _start(executablePath);
        if (launch.Process is null)
        {
            return AntigravityCliRunResult.Failed(AntigravityCliRunOutcome.LaunchFailed) with
            {
                ContainmentUnverified = launch.ContainmentUnverified,
            };
        }

        await using var process = launch.Process;
        return await WaitForCompletionAsync(process, cancellationToken).ConfigureAwait(false);
    }

    private static AntigravityCliProcessLaunchResult StartProduction(string executablePath)
    {
        var process = WindowsAntigravityProcessLauncher.TryStart(
            executablePath,
            out var containmentUnverified);
        return process is null
            ? AntigravityCliProcessLaunchResult.Failed(containmentUnverified)
            : AntigravityCliProcessLaunchResult.Launched(process);
    }

    private async Task<AntigravityCliRunResult> WaitForCompletionAsync(
        IAntigravityCliProcess process,
        CancellationToken cancellationToken)
    {
        using var readCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var signal = new TaskCompletionSource<AntigravityCliRunOutcome>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var stdoutTask = ReadBoundedAsync(
            process.StandardOutput,
            () => signal.TrySetResult(AntigravityCliRunOutcome.OutputLimitExceeded),
            readCancellation.Token);
        var stderrTask = ReadBoundedAsync(
            process.StandardError,
            () => signal.TrySetResult(AntigravityCliRunOutcome.OutputLimitExceeded),
            readCancellation.Token);
        using var cancellation = cancellationToken.Register(
            static state =>
            {
                if (state is TaskCompletionSource<AntigravityCliRunOutcome> completion)
                {
                    completion.TrySetResult(AntigravityCliRunOutcome.Cancelled);
                }
            },
            signal);
        var clock = System.Diagnostics.Stopwatch.StartNew();

        var early = await WaitForDirectExitAsync(
            process,
            signal,
            clock,
            stdoutTask,
            stderrTask,
            readCancellation).ConfigureAwait(false);
        return early ?? await FinishAfterExitAsync(
            process,
            signal,
            clock,
            stdoutTask,
            stderrTask,
            readCancellation).ConfigureAwait(false);
    }

    private async Task<AntigravityCliRunResult?> WaitForDirectExitAsync(
        IAntigravityCliProcess process,
        TaskCompletionSource<AntigravityCliRunOutcome> signal,
        System.Diagnostics.Stopwatch clock,
        Task<StreamReadResult> stdoutTask,
        Task<StreamReadResult> stderrTask,
        CancellationTokenSource readCancellation)
    {
        while (true)
        {
            if (signal.Task.IsCompletedSuccessfully)
            {
                return await FailAsync(
                    process,
                    await signal.Task.ConfigureAwait(false),
                    stdoutTask,
                    stderrTask,
                    readCancellation).ConfigureAwait(false);
            }

            var remaining = _deadline - clock.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                return await FailAsync(
                    process,
                    AntigravityCliRunOutcome.TimedOut,
                    stdoutTask,
                    stderrTask,
                    readCancellation).ConfigureAwait(false);
            }

            var wait = await process.WaitForExitAsync(
                Minimum(remaining, PollInterval)).ConfigureAwait(false);
            if (wait == AntigravityProcessWaitOutcome.Failed)
            {
                return await FailAsync(
                    process,
                    AntigravityCliRunOutcome.ProcessStateFailure,
                    stdoutTask,
                    stderrTask,
                    readCancellation,
                    containmentUnverified: true).ConfigureAwait(false);
            }

            if (wait == AntigravityProcessWaitOutcome.Signaled)
            {
                return null;
            }
        }
    }

    private async Task<AntigravityCliRunResult> FinishAfterExitAsync(
        IAntigravityCliProcess process,
        TaskCompletionSource<AntigravityCliRunOutcome> signal,
        System.Diagnostics.Stopwatch clock,
        Task<StreamReadResult> stdoutTask,
        Task<StreamReadResult> stderrTask,
        CancellationTokenSource readCancellation)
    {
        // The direct child exited. Success still requires exit code 0, a naturally empty
        // owned tree, and complete bounded streams before the same acquisition deadline.
        while (true)
        {
            if (signal.Task.IsCompletedSuccessfully)
            {
                return await FailAsync(
                    process,
                    await signal.Task.ConfigureAwait(false),
                    stdoutTask,
                    stderrTask,
                    readCancellation).ConfigureAwait(false);
            }

            if (!process.TryGetExitCode(out var exitCode))
            {
                return await FailAsync(
                    process,
                    AntigravityCliRunOutcome.ProcessStateFailure,
                    stdoutTask,
                    stderrTask,
                    readCancellation,
                    containmentUnverified: true).ConfigureAwait(false);
            }

            if (exitCode != 0)
            {
                return await FailAsync(
                    process,
                    AntigravityCliRunOutcome.ExitFailure,
                    stdoutTask,
                    stderrTask,
                    readCancellation).ConfigureAwait(false);
            }

            var streamsCompleted = stdoutTask.IsCompleted && stderrTask.IsCompleted;
            var tree = await process.AwaitTreeAsync(TimeSpan.Zero).ConfigureAwait(false);
            if (tree == AntigravityTreeWaitOutcome.Failed)
            {
                return await FailAsync(
                    process,
                    AntigravityCliRunOutcome.ProcessStateFailure,
                    stdoutTask,
                    stderrTask,
                    readCancellation,
                    containmentUnverified: true).ConfigureAwait(false);
            }

            if (streamsCompleted)
            {
                var stdout = await stdoutTask.ConfigureAwait(false);
                var stderr = await stderrTask.ConfigureAwait(false);
                if (StreamFailure(stdout, stderr) is { } outcome)
                {
                    return await FailAsync(
                        process,
                        outcome,
                        stdoutTask,
                        stderrTask,
                        readCancellation).ConfigureAwait(false);
                }

                if (tree == AntigravityTreeWaitOutcome.Empty &&
                    clock.Elapsed < _deadline)
                {
                    return new AntigravityCliRunResult(
                        AntigravityCliRunOutcome.Success,
                        stdout.Content);
                }
            }

            var remaining = _deadline - clock.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                return await FailAsync(
                    process,
                    AntigravityCliRunOutcome.TimedOut,
                    stdoutTask,
                    stderrTask,
                    readCancellation).ConfigureAwait(false);
            }

            await Task.Delay(Minimum(remaining, PollInterval), CancellationToken.None)
                .ConfigureAwait(false);
        }
    }

    private static async Task<AntigravityCliRunResult> FailAsync(
        IAntigravityCliProcess process,
        AntigravityCliRunOutcome outcome,
        Task<StreamReadResult> stdoutTask,
        Task<StreamReadResult> stderrTask,
        CancellationTokenSource readCancellation,
        bool containmentUnverified = false)
    {
        var containmentVerified = await StopAndDrainAsync(
            process,
            stdoutTask,
            stderrTask,
            readCancellation).ConfigureAwait(false);
        return AntigravityCliRunResult.Failed(outcome) with
        {
            ContainmentUnverified = containmentUnverified || !containmentVerified,
        };
    }

    private static async Task<bool> StopAndDrainAsync(
        IAntigravityCliProcess process,
        Task<StreamReadResult> stdoutTask,
        Task<StreamReadResult> stderrTask,
        CancellationTokenSource readCancellation)
    {
        var terminationAccepted = process.TerminateTree();
        var exit = await process.WaitForExitAsync(TreeTerminationGrace).ConfigureAwait(false);
        var tree = await process.AwaitTreeAsync(TreeTerminationGrace).ConfigureAwait(false);
        await readCancellation.CancelAsync().ConfigureAwait(false);
        _ = await Task.WhenAny(
            Task.WhenAll(stdoutTask, stderrTask),
            Task.Delay(StreamDrainGrace, CancellationToken.None)).ConfigureAwait(false);
        return terminationAccepted &&
            exit == AntigravityProcessWaitOutcome.Signaled &&
            tree == AntigravityTreeWaitOutcome.Empty;
    }

    private static AntigravityCliRunOutcome? StreamFailure(
        StreamReadResult stdout,
        StreamReadResult stderr)
    {
        if (stdout.Status == StreamReadStatus.Overflow || stderr.Status == StreamReadStatus.Overflow)
        {
            return AntigravityCliRunOutcome.OutputLimitExceeded;
        }

        if (stdout.Status == StreamReadStatus.Cancelled || stderr.Status == StreamReadStatus.Cancelled)
        {
            return AntigravityCliRunOutcome.Cancelled;
        }

        if (stdout.Status == StreamReadStatus.Failed || stderr.Status == StreamReadStatus.Failed)
        {
            return AntigravityCliRunOutcome.StreamFailure;
        }

        return null;
    }

    private static TimeSpan Minimum(TimeSpan left, TimeSpan right) =>
        left <= right ? left : right;

    private static async Task<StreamReadResult> ReadBoundedAsync(
        Stream stream,
        Action onOverflow,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[81920];
        using var output = new MemoryStream();
        try
        {
            while (true)
            {
                var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return new StreamReadResult(
                        output.ToArray(),
                        StreamReadStatus.Completed);
                }

                if (output.Length + read > MaximumStreamBytes)
                {
                    onOverflow();
                    return new StreamReadResult(
                        ReadOnlyMemory<byte>.Empty,
                        StreamReadStatus.Overflow);
                }

                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken)
                    .ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new StreamReadResult(
                ReadOnlyMemory<byte>.Empty,
                StreamReadStatus.Cancelled);
        }
        catch (IOException)
        {
            return new StreamReadResult(
                output.ToArray(),
                StreamReadStatus.Failed);
        }
        catch (ObjectDisposedException)
        {
            return new StreamReadResult(
                output.ToArray(),
                StreamReadStatus.Failed);
        }
    }

    private enum StreamReadStatus
    {
        Completed,
        Overflow,
        Failed,
        Cancelled,
    }

    private sealed record StreamReadResult(
        ReadOnlyMemory<byte> Content,
        StreamReadStatus Status);
}
