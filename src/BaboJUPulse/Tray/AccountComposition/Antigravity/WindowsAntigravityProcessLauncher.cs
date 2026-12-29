using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using BaboJUPulse.Core.Providers.Antigravity;
using Microsoft.Win32.SafeHandles;

namespace BaboJUPulse.Tray.AccountComposition.Antigravity;

/// <summary>
/// Creates one suspended process, assigns it to an owned job object before resume, and
/// exposes only tree termination and completion operations. Standard input is closed
/// after launch so the child observes end-of-input. This type owns every native handle
/// and keeps the process handle referenced until each bounded native wait completes.
/// </summary>
internal sealed class WindowsAntigravityProcessLauncher : IAntigravityCliProcess
{
    private const uint LaunchTerminationMilliseconds = 2000;
    private const int TreePollMilliseconds = 50;

    private readonly SafeProcessHandle _process;
    private readonly AntigravityNativeMethods.SafeJobHandle _job;
    private readonly AnonymousPipeServerStream _standardOutput;
    private readonly AnonymousPipeServerStream _standardError;
    private bool _disposed;

    internal WindowsAntigravityProcessLauncher(
        SafeProcessHandle process,
        AntigravityNativeMethods.SafeJobHandle job,
        AnonymousPipeServerStream standardOutput,
        AnonymousPipeServerStream standardError)
    {
        _process = process;
        _job = job;
        _standardOutput = standardOutput;
        _standardError = standardError;
    }

    public Stream StandardOutput => _standardOutput;

    public Stream StandardError => _standardError;

    internal static WindowsAntigravityProcessLauncher? TryStart(
        string executablePath,
        out bool containmentUnverified)
    {
        containmentUnverified = false;
        if (!AntigravityChildEnvironment.TryBuildCurrentEnvironmentBlock(
                out var environmentBlock))
        {
            return null;
        }

        AnonymousPipeServerStream? input = null;
        AnonymousPipeServerStream? output = null;
        AnonymousPipeServerStream? error = null;
        SafeProcessHandle? process = null;
        AntigravityNativeMethods.SafeJobHandle? job = null;
        var thread = IntPtr.Zero;
        try
        {
            input = new AnonymousPipeServerStream(
                PipeDirection.Out,
                HandleInheritability.Inheritable);
            output = new AnonymousPipeServerStream(
                PipeDirection.In,
                HandleInheritability.Inheritable);
            error = new AnonymousPipeServerStream(
                PipeDirection.In,
                HandleInheritability.Inheritable);
            var startup = new AntigravityNativeMethods.StartupInfo
            {
                Size = Marshal.SizeOf<AntigravityNativeMethods.StartupInfo>(),
                Flags = AntigravityNativeMethods.StartfUseStdHandles,
                StandardInput = input.ClientSafePipeHandle.DangerousGetHandle(),
                StandardOutput = output.ClientSafePipeHandle.DangerousGetHandle(),
                StandardError = error.ClientSafePipeHandle.DangerousGetHandle(),
            };

            if (!AntigravityNativeMethods.CreateProcess(
                    executablePath,
                    BuildCommandLine(executablePath),
                    IntPtr.Zero,
                    IntPtr.Zero,
                    inheritHandles: true,
                    AntigravityNativeMethods.CreateSuspended |
                        AntigravityNativeMethods.CreateNoWindow |
                        AntigravityNativeMethods.CreateUnicodeEnvironment,
                    environmentBlock,
                    currentDirectory: null,
                    ref startup,
                    out var processInformation))
            {
                return null;
            }

            process = new SafeProcessHandle(processInformation.Process, ownsHandle: true);
            thread = processInformation.Thread;
            job = new AntigravityNativeMethods.SafeJobHandle(
                AntigravityNativeMethods.CreateJobObject(IntPtr.Zero, null));
            if (job.IsInvalid ||
                !ConfigureJob(job) ||
                !AntigravityNativeMethods.AssignProcessToJobObject(
                    job,
                    processInformation.Process))
            {
                containmentUnverified = !TerminateSuspendedProcess(job, process, ref thread);
                return null;
            }

            input.DisposeLocalCopyOfClientHandle();
            output.DisposeLocalCopyOfClientHandle();
            error.DisposeLocalCopyOfClientHandle();
            input.Dispose();
            input = null;
            var resume = AntigravityNativeMethods.ResumeThread(thread);
            if (resume != 1)
            {
                containmentUnverified = !TerminateSuspendedProcess(job, process, ref thread);
                return null;
            }

            CloseThread(ref thread);
            var launcher = new WindowsAntigravityProcessLauncher(process, job, output, error);
            process = null;
            job = null;
            output = null;
            error = null;
            return launcher;
        }
        finally
        {
            CloseThread(ref thread);
            input?.Dispose();
            output?.Dispose();
            error?.Dispose();
            job?.Dispose();
            process?.Dispose();
        }
    }

    public async Task<AntigravityProcessWaitOutcome> WaitForExitAsync(TimeSpan timeout)
    {
        var milliseconds = (uint)Math.Clamp(timeout.TotalMilliseconds, 0, int.MaxValue);
        var referenceAdded = false;
        try
        {
            try
            {
                _process.DangerousAddRef(ref referenceAdded);
            }
            catch (ObjectDisposedException)
            {
                return AntigravityProcessWaitOutcome.Failed;
            }

            var handle = _process.DangerousGetHandle();
            var result = await Task.Run(
                () => AntigravityNativeMethods.WaitForSingleObject(handle, milliseconds))
                .ConfigureAwait(false);
            return result switch
            {
                AntigravityNativeMethods.WaitObject0 => AntigravityProcessWaitOutcome.Signaled,
                AntigravityNativeMethods.WaitTimeout => AntigravityProcessWaitOutcome.TimedOut,
                _ => AntigravityProcessWaitOutcome.Failed,
            };
        }
        finally
        {
            if (referenceAdded)
            {
                _process.DangerousRelease();
            }
        }
    }

    public async Task<AntigravityTreeWaitOutcome> AwaitTreeAsync(TimeSpan timeout)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            try
            {
                if (!AntigravityNativeMethods.QueryInformationJobObject(
                        _job,
                        AntigravityNativeMethods.JobObjectBasicAccountingInformationClass,
                        out var information,
                        (uint)Marshal.SizeOf<AntigravityNativeMethods.JobObjectBasicAccountingInformation>(),
                        IntPtr.Zero))
                {
                    return AntigravityTreeWaitOutcome.Failed;
                }

                if (information.ActiveProcesses == 0)
                {
                    return AntigravityTreeWaitOutcome.Empty;
                }
            }
            catch (ObjectDisposedException)
            {
                return AntigravityTreeWaitOutcome.Failed;
            }

            var remaining = timeout - clock.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                return AntigravityTreeWaitOutcome.TimedOut;
            }

            var delay = TimeSpan.FromMilliseconds(
                Math.Min(TreePollMilliseconds, remaining.TotalMilliseconds));
            await Task.Delay(delay, CancellationToken.None).ConfigureAwait(false);
        }
    }

    public bool TerminateTree()
    {
        try
        {
            return AntigravityNativeMethods.TerminateJobObject(_job, 1);
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    public bool TryGetExitCode(out uint exitCode)
    {
        exitCode = 0;
        var referenceAdded = false;
        try
        {
            _process.DangerousAddRef(ref referenceAdded);
        }
        catch (ObjectDisposedException)
        {
            return false;
        }

        try
        {
            return AntigravityNativeMethods.GetExitCodeProcess(
                _process.DangerousGetHandle(),
                out exitCode);
        }
        finally
        {
            if (referenceAdded)
            {
                _process.DangerousRelease();
            }
        }
    }

    internal static char[] BuildCommandLine(string executablePath) =>
        (AntigravityManualCommandLine.Build(executablePath) + '\0').ToCharArray();

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _standardOutput.DisposeAsync().ConfigureAwait(false);
        await _standardError.DisposeAsync().ConfigureAwait(false);
        _job.Dispose();
        _process.Dispose();
    }

    private static bool ConfigureJob(AntigravityNativeMethods.SafeJobHandle job)
    {
        var information = new AntigravityNativeMethods.JobObjectExtendedLimitInformation();
        information.BasicLimitInformation.LimitFlags =
            AntigravityNativeMethods.JobObjectLimitKillOnJobClose;
        return AntigravityNativeMethods.SetInformationJobObject(
            job,
            AntigravityNativeMethods.JobObjectExtendedLimitInformationClass,
            ref information,
            (uint)Marshal.SizeOf<AntigravityNativeMethods.JobObjectExtendedLimitInformation>());
    }

    private static bool TerminateSuspendedProcess(
        AntigravityNativeMethods.SafeJobHandle? job,
        SafeProcessHandle process,
        ref IntPtr thread)
    {
        CloseThread(ref thread);
        if (job is not null && !job.IsInvalid)
        {
            _ = AntigravityNativeMethods.TerminateJobObject(job, 1);
        }

        var handle = process.DangerousGetHandle();
        _ = AntigravityNativeMethods.TerminateProcess(handle, 1);
        var wait = AntigravityNativeMethods.WaitForSingleObject(
            handle,
            LaunchTerminationMilliseconds);
        return wait == AntigravityNativeMethods.WaitObject0;
    }

    private static void CloseThread(ref IntPtr thread)
    {
        if (thread == IntPtr.Zero)
        {
            return;
        }

        _ = AntigravityNativeMethods.CloseHandle(thread);
        thread = IntPtr.Zero;
    }
}
