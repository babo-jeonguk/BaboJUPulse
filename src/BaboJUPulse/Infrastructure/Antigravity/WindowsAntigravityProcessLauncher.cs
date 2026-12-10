using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using BaboJUPulse.Core.Quotas.Antigravity;
using Microsoft.Win32.SafeHandles;

namespace BaboJUPulse.Infrastructure.Antigravity;

/// <summary>
/// Creates one suspended process, assigns it to an owned job object before resume, and
/// exposes only tree termination and completion operations. Standard input is closed
/// after launch so the child observes end-of-input. This type owns every native handle.
/// </summary>
internal sealed class WindowsAntigravityProcessLauncher : IAsyncDisposable
{
    private readonly SafeProcessHandle _process;
    private readonly AntigravityNativeMethods.SafeJobHandle _job;
    private readonly AnonymousPipeServerStream _standardOutput;
    private readonly AnonymousPipeServerStream _standardError;
    private bool _disposed;

    private WindowsAntigravityProcessLauncher(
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

    internal Stream StandardOutput => _standardOutput;

    internal Stream StandardError => _standardError;

    internal static WindowsAntigravityProcessLauncher? TryStart(string executablePath)
    {
        AnonymousPipeServerStream? input = null;
        AnonymousPipeServerStream? output = null;
        AnonymousPipeServerStream? error = null;
        SafeProcessHandle? process = null;
        AntigravityNativeMethods.SafeJobHandle? job = null;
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
                    IntPtr.Zero,
                    currentDirectory: null,
                    ref startup,
                    out var processInformation))
            {
                return null;
            }

            process = new SafeProcessHandle(processInformation.Process, ownsHandle: true);
            job = new AntigravityNativeMethods.SafeJobHandle(
                AntigravityNativeMethods.CreateJobObject(IntPtr.Zero, null));
            if (job.IsInvalid ||
                !ConfigureJob(job) ||
                !AntigravityNativeMethods.AssignProcessToJobObject(
                    job,
                    processInformation.Process))
            {
                _ = AntigravityNativeMethods.TerminateProcess(processInformation.Process, 1);
                CloseThread(processInformation.Thread);
                return null;
            }

            input.DisposeLocalCopyOfClientHandle();
            output.DisposeLocalCopyOfClientHandle();
            error.DisposeLocalCopyOfClientHandle();
            input.Dispose();
            input = null;
            _ = AntigravityNativeMethods.ResumeThread(processInformation.Thread);
            CloseThread(processInformation.Thread);
            var launcher = new WindowsAntigravityProcessLauncher(process, job, output, error);
            process = null;
            job = null;
            output = null;
            error = null;
            return launcher;
        }
        finally
        {
            input?.Dispose();
            output?.Dispose();
            error?.Dispose();
            job?.Dispose();
            process?.Dispose();
        }
    }

    internal async Task WaitForExitAsync()
    {
        var handle = _process.DangerousGetHandle();
        await Task.Run(
            () => AntigravityNativeMethods.WaitForSingleObject(
                handle,
                AntigravityNativeMethods.Infinite)).ConfigureAwait(false);
    }

    internal async Task<bool> AwaitTreeAsync(TimeSpan timeout)
    {
        var attempts = Math.Max(1, (int)(timeout.TotalMilliseconds / 50));
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            if (!AntigravityNativeMethods.QueryInformationJobObject(
                    _job,
                    AntigravityNativeMethods.JobObjectBasicAccountingInformationClass,
                    out var information,
                    (uint)Marshal.SizeOf<AntigravityNativeMethods.JobObjectBasicAccountingInformation>(),
                    IntPtr.Zero))
            {
                return false;
            }

            if (information.ActiveProcesses == 0)
            {
                return true;
            }

            await Task.Delay(50, CancellationToken.None).ConfigureAwait(false);
        }

        return false;
    }

    internal bool TerminateTree() =>
        AntigravityNativeMethods.TerminateJobObject(_job, 1);

    internal bool TryGetExitCode(out uint exitCode) =>
        AntigravityNativeMethods.GetExitCodeProcess(_process.DangerousGetHandle(), out exitCode);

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

    private static void CloseThread(IntPtr thread)
    {
        if (thread != IntPtr.Zero)
        {
            _ = AntigravityNativeMethods.CloseHandle(thread);
        }
    }
}
