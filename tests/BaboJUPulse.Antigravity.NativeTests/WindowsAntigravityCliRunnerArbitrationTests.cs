using System.Text;
using BaboJUPulse.Core.Providers.Antigravity;
using BaboJUPulse.Tray.AccountComposition.Antigravity;

namespace BaboJUPulse.Antigravity.NativeTests;

public sealed class WindowsAntigravityCliRunnerArbitrationTests
{
    private const string Json =
        "{\"status\":\"SUCCESS\",\"command\":{\"name\":\"usage\",\"data\":{\"groups\":[]}}}";

    [Fact]
    public async Task ExitBeforeStderrOverflowIsNotSuccess()
    {
        using var stdout = new MemoryStream(Encoding.UTF8.GetBytes(Json));
        var overflowGate = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        using var stderr = new GatedOverflowStream(overflowGate.Task);
        await using var process = new FakeCliProcess(stdout, stderr) { ExitImmediately = true };

        var run = RunAsync(process);
        await process.ExitObserved.Task.WaitAsync(TimeSpan.FromSeconds(5));
        overflowGate.TrySetResult();

        var result = await run;

        Assert.Equal(AntigravityCliRunOutcome.OutputLimitExceeded, result.Outcome);
        Assert.True(result.StandardOutput.IsEmpty);
    }

    [Fact]
    public async Task AStreamReadFailureIsNotSuccess()
    {
        using var stdout = new ThrowingReadStream(Encoding.UTF8.GetBytes(Json));
        using var stderr = new MemoryStream();
        await using var process = new FakeCliProcess(stdout, stderr) { ExitImmediately = true };

        var result = await RunAsync(process);

        Assert.Equal(AntigravityCliRunOutcome.StreamFailure, result.Outcome);
        Assert.True(result.StandardOutput.IsEmpty);
    }

    [Fact]
    public async Task CancellationAfterParentExitIsNotSuccess()
    {
        using var stdout = new BlockingReadStream();
        using var stderr = new MemoryStream();
        await using var process = new FakeCliProcess(stdout, stderr) { ExitImmediately = true };
        using var cancellation = new CancellationTokenSource();

        var run = RunAsync(process, cancellation.Token);
        await process.ExitObserved.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await cancellation.CancelAsync();

        var result = await run;

        Assert.Equal(AntigravityCliRunOutcome.Cancelled, result.Outcome);
        Assert.True(result.StandardOutput.IsEmpty);
    }

    [Fact]
    public async Task ParentExitBeforeTreeCompletionIsNotSuccess()
    {
        using var stdout = new MemoryStream(Encoding.UTF8.GetBytes(Json));
        using var stderr = new MemoryStream();
        await using var process = new FakeCliProcess(stdout, stderr)
        {
            ExitImmediately = true,
            TreeOutcome = AntigravityTreeWaitOutcome.TimedOut,
        };

        var result = await RunAsync(process, TimeSpan.FromMilliseconds(250));

        Assert.Equal(AntigravityCliRunOutcome.TimedOut, result.Outcome);
        Assert.True(process.TerminateCalls > 0);
        Assert.True(result.StandardOutput.IsEmpty);
    }

    [Fact]
    public async Task NaturalTreeCompletionWithinTheDeadlineIsSuccess()
    {
        using var stdout = new MemoryStream(Encoding.UTF8.GetBytes(Json));
        using var stderr = new MemoryStream();
        await using var process = new FakeCliProcess(stdout, stderr) { ExitImmediately = true };

        var result = await RunAsync(process);

        Assert.Equal(AntigravityCliRunOutcome.Success, result.Outcome);
        Assert.Equal(0, process.TerminateCalls);
        Assert.False(result.ContainmentUnverified);
    }

    [Fact]
    public async Task NativeWaitFailureIsAnUnverifiedFailure()
    {
        using var stdout = new MemoryStream(Encoding.UTF8.GetBytes(Json));
        using var stderr = new MemoryStream();
        await using var process = new FakeCliProcess(stdout, stderr) { WaitFailure = true };

        var result = await RunAsync(process);

        Assert.Equal(AntigravityCliRunOutcome.ProcessStateFailure, result.Outcome);
        Assert.True(result.ContainmentUnverified);
    }

    [Fact]
    public async Task FailedTerminationIsAnUnverifiedFailure()
    {
        using var stdout = new MemoryStream(Encoding.UTF8.GetBytes(Json));
        using var stderr = new MemoryStream();
        await using var process = new FakeCliProcess(stdout, stderr)
        {
            ExitImmediately = true,
            TerminateSucceeds = false,
            TreeOutcome = AntigravityTreeWaitOutcome.TimedOut,
        };

        var result = await RunAsync(process, TimeSpan.FromMilliseconds(100));

        Assert.Equal(AntigravityCliRunOutcome.TimedOut, result.Outcome);
        Assert.True(result.ContainmentUnverified);
    }

    [Fact]
    public async Task CancelledTokenDoesNotStartAProcess()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var starts = 0;
        var runner = new WindowsAntigravityCliRunner(
            _ =>
            {
                starts++;
                return AntigravityCliProcessLaunchResult.Failed(containmentUnverified: false);
            },
            TimeSpan.FromSeconds(1),
            requireWindows: false);

        var result = await runner.RunAsync("selected.exe", cancellation.Token);

        Assert.Equal(AntigravityCliRunOutcome.Cancelled, result.Outcome);
        Assert.Equal(0, starts);
    }

    private static Task<AntigravityCliRunResult> RunAsync(FakeCliProcess process) =>
        RunAsync(process, TimeSpan.FromSeconds(2), CancellationToken.None);

    private static Task<AntigravityCliRunResult> RunAsync(
        FakeCliProcess process,
        TimeSpan deadline) =>
        RunAsync(process, deadline, CancellationToken.None);

    private static Task<AntigravityCliRunResult> RunAsync(
        FakeCliProcess process,
        CancellationToken cancellationToken) =>
        RunAsync(process, TimeSpan.FromSeconds(2), cancellationToken);

    private static async Task<AntigravityCliRunResult> RunAsync(
        FakeCliProcess process,
        TimeSpan deadline,
        CancellationToken cancellationToken)
    {
        var runner = new WindowsAntigravityCliRunner(
            _ => AntigravityCliProcessLaunchResult.Launched(process),
            deadline,
            requireWindows: false);
        return await runner.RunAsync("selected.exe", cancellationToken);
    }

    private sealed class FakeCliProcess : IAntigravityCliProcess
    {
        private readonly TaskCompletionSource _exit =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool _terminated;
        private bool _disposed;

        internal FakeCliProcess(Stream standardOutput, Stream standardError)
        {
            StandardOutput = standardOutput;
            StandardError = standardError;
        }

        public Stream StandardOutput { get; }

        public Stream StandardError { get; }

        internal bool ExitImmediately { get; init; }

        internal bool WaitFailure { get; init; }

        internal bool TerminateSucceeds { get; init; } = true;

        internal AntigravityTreeWaitOutcome TreeOutcome { get; init; } =
            AntigravityTreeWaitOutcome.Empty;

        internal int TerminateCalls { get; private set; }

        internal TaskCompletionSource ExitObserved { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<AntigravityProcessWaitOutcome> WaitForExitAsync(TimeSpan timeout)
        {
            if (WaitFailure)
            {
                return AntigravityProcessWaitOutcome.Failed;
            }

            if (ExitImmediately)
            {
                _exit.TrySetResult();
            }

            if (_exit.Task.IsCompleted)
            {
                ExitObserved.TrySetResult();
                return AntigravityProcessWaitOutcome.Signaled;
            }

            var completed = await Task.WhenAny(
                _exit.Task,
                Task.Delay(timeout, CancellationToken.None)).ConfigureAwait(false);
            if (completed != _exit.Task)
            {
                return AntigravityProcessWaitOutcome.TimedOut;
            }

            ExitObserved.TrySetResult();
            return AntigravityProcessWaitOutcome.Signaled;
        }

        public Task<AntigravityTreeWaitOutcome> AwaitTreeAsync(TimeSpan timeout)
        {
            _ = timeout;
            if (_terminated)
            {
                return Task.FromResult(AntigravityTreeWaitOutcome.Empty);
            }

            return Task.FromResult(TreeOutcome);
        }

        public bool TerminateTree()
        {
            TerminateCalls++;
            if (!TerminateSucceeds)
            {
                return false;
            }

            _terminated = true;
            _exit.TrySetResult();
            return true;
        }

        public bool TryGetExitCode(out uint exitCode)
        {
            exitCode = 0;
            return true;
        }

        public async ValueTask DisposeAsync()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            await StandardOutput.DisposeAsync().ConfigureAwait(false);
            await StandardError.DisposeAsync().ConfigureAwait(false);
        }
    }

    private sealed class GatedOverflowStream : Stream
    {
        private readonly Task _gate;

        internal GatedOverflowStream(Task gate)
        {
            _gate = gate;
        }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            var count = Math.Min(buffer.Length, 81920);
            buffer.Span[..count].Fill((byte)'x');
            return count;
        }

        public override Task<int> ReadAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
    }

    private sealed class BlockingReadStream : Stream
    {
        private readonly TaskCompletionSource _release =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            _ = buffer;
            await _release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return 0;
        }

        public override Task<int> ReadAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            _release.TrySetResult();
            base.Dispose(disposing);
        }
    }

    private sealed class ThrowingReadStream : Stream
    {
        private readonly byte[] _content;
        private bool _returned;

        internal ThrowingReadStream(byte[] content)
        {
            _content = content;
        }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            _ = cancellationToken;
            if (_returned)
            {
                return ValueTask.FromException<int>(new IOException("simulated read failure"));
            }

            _returned = true;
            _content.AsSpan().CopyTo(buffer.Span);
            return ValueTask.FromResult(_content.Length);
        }

        public override Task<int> ReadAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
    }
}
