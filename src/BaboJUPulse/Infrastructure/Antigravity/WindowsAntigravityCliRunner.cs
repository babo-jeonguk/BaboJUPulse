using System.IO;
using BaboJUPulse.Core.Quotas.Antigravity;

namespace BaboJUPulse.Infrastructure.Antigravity;

/// <summary>
/// Runs exactly one fixed-argument Antigravity CLI process. The process launcher owns the
/// suspended launch, job object, and hidden redirected streams. This type enforces the
/// 18-second deadline, the 1 MiB per-stream bound, concurrent draining, and awaited tree
/// termination on timeout, overflow, cancellation, or shutdown.
/// </summary>
internal sealed class WindowsAntigravityCliRunner : IAntigravityCliRunner
{
    internal const int MaximumStreamBytes = 1024 * 1024;
    internal static readonly TimeSpan Deadline = TimeSpan.FromSeconds(18);
    private static readonly TimeSpan TreeCompletionGrace = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan TreeTerminationGrace = TimeSpan.FromSeconds(2);

    public async Task<AntigravityCliRunResult> RunAsync(
        string executablePath,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        if (!OperatingSystem.IsWindows())
        {
            return AntigravityCliRunResult.Failed(AntigravityCliRunOutcome.LaunchFailed);
        }

        await using var process = WindowsAntigravityProcessLauncher.TryStart(executablePath);
        return process is null
            ? AntigravityCliRunResult.Failed(AntigravityCliRunOutcome.LaunchFailed)
            : await WaitForCompletionAsync(process, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<AntigravityCliRunResult> WaitForCompletionAsync(
        WindowsAntigravityProcessLauncher process,
        CancellationToken cancellationToken)
    {
        using var readCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var overflow = new TaskCompletionSource<AntigravityCliRunOutcome>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var stdoutTask = ReadBoundedAsync(
            process.StandardOutput,
            () => overflow.TrySetResult(AntigravityCliRunOutcome.OutputLimitExceeded),
            readCancellation.Token);
        var stderrTask = ReadBoundedAsync(
            process.StandardError,
            () => overflow.TrySetResult(AntigravityCliRunOutcome.OutputLimitExceeded),
            readCancellation.Token);

        var exitTask = process.WaitForExitAsync();
        using var cancellation = cancellationToken.Register(
            static state =>
            {
                if (state is TaskCompletionSource<AntigravityCliRunOutcome> completion)
                {
                    completion.TrySetResult(AntigravityCliRunOutcome.Cancelled);
                }
            },
            overflow);
        var finished = await Task.WhenAny(
            exitTask,
            Task.Delay(Deadline, CancellationToken.None),
            overflow.Task).ConfigureAwait(false);

        if (finished == exitTask)
        {
            return await FinishAfterExitAsync(
                process,
                stdoutTask,
                stderrTask,
                readCancellation).ConfigureAwait(false);
        }

        var outcome = finished == overflow.Task && overflow.Task.IsCompletedSuccessfully
            ? await overflow.Task.ConfigureAwait(false)
            : cancellationToken.IsCancellationRequested
                ? AntigravityCliRunOutcome.Cancelled
                : AntigravityCliRunOutcome.TimedOut;
        var containmentVerified = await TerminateTreeAsync(
            process,
            stdoutTask,
            stderrTask,
            readCancellation).ConfigureAwait(false);
        return AntigravityCliRunResult.Failed(outcome) with
        {
            ContainmentUnverified = !containmentVerified,
        };
    }

    private static async Task<AntigravityCliRunResult> FinishAfterExitAsync(
        WindowsAntigravityProcessLauncher process,
        Task<StreamReadResult> stdoutTask,
        Task<StreamReadResult> stderrTask,
        CancellationTokenSource readCancellation)
    {
        var containmentVerified = await process.AwaitTreeAsync(TreeCompletionGrace)
            .ConfigureAwait(false);
        if (!containmentVerified)
        {
            // A descendant still owns the tree after the direct child exited. Give the
            // owned tree a bounded grace, then terminate only the owned job and await it.
            containmentVerified = process.TerminateTree() &&
                await process.AwaitTreeAsync(TreeTerminationGrace).ConfigureAwait(false);
        }

        var streams = Task.WhenAll(stdoutTask, stderrTask);
        var drained = await Task.WhenAny(
            streams,
            Task.Delay(TreeTerminationGrace, CancellationToken.None)).ConfigureAwait(false);
        if (drained != streams)
        {
            containmentVerified &= process.TerminateTree() &&
                await process.AwaitTreeAsync(TreeTerminationGrace).ConfigureAwait(false);
            await readCancellation.CancelAsync().ConfigureAwait(false);
            streams = Task.WhenAll(stdoutTask, stderrTask);
        }

        var output = await stdoutTask.ConfigureAwait(false);
        _ = await stderrTask.ConfigureAwait(false);
        if (output.Overflow)
        {
            return AntigravityCliRunResult.Failed(AntigravityCliRunOutcome.OutputLimitExceeded) with
            {
                ContainmentUnverified = !containmentVerified,
            };
        }

        var success = process.TryGetExitCode(out var exitCode) && exitCode == 0;
        return (success
                ? new AntigravityCliRunResult(AntigravityCliRunOutcome.Success, output.Content)
                : AntigravityCliRunResult.Failed(AntigravityCliRunOutcome.ExitFailure)) with
        {
            ContainmentUnverified = !containmentVerified,
        };
    }

    private static async Task<bool> TerminateTreeAsync(
        WindowsAntigravityProcessLauncher process,
        Task<StreamReadResult> stdoutTask,
        Task<StreamReadResult> stderrTask,
        CancellationTokenSource readCancellation)
    {
        var terminationAccepted = process.TerminateTree();
        _ = await Task.WhenAny(
            process.WaitForExitAsync(),
            Task.Delay(TimeSpan.FromSeconds(5), CancellationToken.None)).ConfigureAwait(false);
        var containmentVerified = terminationAccepted &&
            await process.AwaitTreeAsync(TreeTerminationGrace).ConfigureAwait(false);
        await readCancellation.CancelAsync().ConfigureAwait(false);
        _ = await Task.WhenAny(
            Task.WhenAll(stdoutTask, stderrTask),
            Task.Delay(TreeTerminationGrace, CancellationToken.None)).ConfigureAwait(false);
        return containmentVerified;
    }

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
                    return new StreamReadResult(output.ToArray(), Overflow: false);
                }

                if (output.Length + read > MaximumStreamBytes)
                {
                    onOverflow();
                    return new StreamReadResult(ReadOnlyMemory<byte>.Empty, Overflow: true);
                }

                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken)
                    .ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new StreamReadResult(ReadOnlyMemory<byte>.Empty, Overflow: false);
        }
        catch (IOException)
        {
            return new StreamReadResult(output.ToArray(), Overflow: false);
        }
    }

    private sealed record StreamReadResult(ReadOnlyMemory<byte> Content, bool Overflow);
}
