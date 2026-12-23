using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using BaboJUPulse.Infrastructure.Antigravity;
using Microsoft.Win32.SafeHandles;

namespace BaboJUPulse.Antigravity.NativeTests;

[Collection(WindowsNativeFixture.Name)]
public sealed class WindowsAntigravityProcessLauncherTests
{
    private const string ChildName = "BaboJUPulse.Antigravity.TestChild";
    private static string ChildPath => Path.Combine(AppContext.BaseDirectory, ChildName + ".exe");

    [DllImport("kernel32.dll", EntryPoint = "SetEnvironmentVariableW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetEnvironmentVariable(string name, string? value);

    [Fact]
    public void MissingExecutableIsALaunchFailureWithVerifiedContainment()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var process = WindowsAntigravityProcessLauncher.TryStart(
            Path.Combine(AppContext.BaseDirectory, "missing.exe"),
            out var containmentUnverified);

        Assert.Null(process);
        Assert.False(containmentUnverified);
    }

    [Fact]
    public async Task NormalChildExitsWithAReadableCodeAndAnEmptyTree()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var process = Start("success");
        Assert.NotNull(process);
        try
        {
            Assert.Equal(
                AntigravityProcessWaitOutcome.Signaled,
                await process.WaitForExitAsync(TimeSpan.FromSeconds(5)));
            Assert.True(process.TryGetExitCode(out var exitCode));
            Assert.Equal(0u, exitCode);
            Assert.Equal(
                AntigravityTreeWaitOutcome.Empty,
                await process.AwaitTreeAsync(TimeSpan.FromSeconds(2)));
        }
        finally
        {
            await process.DisposeAsync();
            ResetMode();
        }
    }

    [Fact]
    public async Task ChildReceivesDisabledAutoUpdateAndSentinelWithoutChangingParent()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        const string sentinelName = "BJU_ANTIGRAVITY_FAKE_SENTINEL_Ü";
        const string sentinelValue = "sentinel=값";
        const string driveName = "=Q:";
        const string driveValue = "Q:\\bju-synthetic";
        var previousAutoUpdate = Environment.GetEnvironmentVariable("AGY_CLI_DISABLE_AUTO_UPDATE");
        var previousSentinel = Environment.GetEnvironmentVariable(sentinelName);
        try
        {
            Environment.SetEnvironmentVariable("AGY_CLI_DISABLE_AUTO_UPDATE", "false");
            Environment.SetEnvironmentVariable(sentinelName, sentinelValue);
            Assert.True(SetEnvironmentVariable(driveName, driveValue));
            var process = Start("environment");
            Assert.NotNull(process);
            try
            {
                Assert.Equal(
                    AntigravityProcessWaitOutcome.Signaled,
                    await process.WaitForExitAsync(TimeSpan.FromSeconds(5)));
                Assert.True(process.TryGetExitCode(out var exitCode));
                Assert.Equal(0u, exitCode);
                Assert.Equal("false", Environment.GetEnvironmentVariable("AGY_CLI_DISABLE_AUTO_UPDATE"));
                Assert.Equal(sentinelValue, Environment.GetEnvironmentVariable(sentinelName));
                Assert.Equal(driveValue, ReadEnvironmentEntry(driveName));
            }
            finally
            {
                await process.DisposeAsync();
                ResetMode();
            }
        }
        finally
        {
            _ = SetEnvironmentVariable(driveName, null);
            Environment.SetEnvironmentVariable("AGY_CLI_DISABLE_AUTO_UPDATE", previousAutoUpdate);
            Environment.SetEnvironmentVariable(sentinelName, previousSentinel);
        }
    }

    private static string? ReadEnvironmentEntry(string name)
    {
        if (!AntigravityNativeMethods.TryReadCurrentEnvironmentBlock(out var block))
        {
            return null;
        }

        var content = new string(block);
        foreach (var segment in content.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var separatorAfterFirst = segment.Length > 1 ? segment.IndexOf('=', 1) : -1;
            if (separatorAfterFirst > 0 &&
                string.Equals(segment[..separatorAfterFirst], name, StringComparison.OrdinalIgnoreCase))
            {
                return segment[(separatorAfterFirst + 1)..];
            }
        }

        return null;
    }

    [Fact]
    public async Task TimeoutIsReportedAndTerminationIsAwaited()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var process = Start("timeout");
        Assert.NotNull(process);
        try
        {
            Assert.Equal(
                AntigravityProcessWaitOutcome.TimedOut,
                await process.WaitForExitAsync(TimeSpan.FromMilliseconds(200)));
            Assert.True(process.TerminateTree());
            Assert.Equal(
                AntigravityProcessWaitOutcome.Signaled,
                await process.WaitForExitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(
                AntigravityTreeWaitOutcome.Empty,
                await process.AwaitTreeAsync(TimeSpan.FromSeconds(2)));
            Assert.True(process.TryGetExitCode(out var exitCode));
            Assert.NotEqual(0u, exitCode);
        }
        finally
        {
            await process.DisposeAsync();
            ResetMode();
        }

        await AssertNoOwnedChildAsync();
    }

    [Fact]
    public async Task DisposingDuringAnOutstandingWaitKeepsTheHandleAlive()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var process = Start("timeout");
        Assert.NotNull(process);
        var wait = process.WaitForExitAsync(TimeSpan.FromSeconds(10));
        await Task.Delay(100);
        await process.DisposeAsync();

        Assert.Equal(AntigravityProcessWaitOutcome.Signaled, await wait);

        await Task.Delay(500);
        await AssertNoOwnedChildAsync();
        ResetMode();
    }

    [Fact]
    public async Task InvalidNativeHandlesNeverReportSuccessOrVerifiedContainment()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var output = new AnonymousPipeServerStream(PipeDirection.In);
        var error = new AnonymousPipeServerStream(PipeDirection.In);
        var launcher = new WindowsAntigravityProcessLauncher(
            new SafeProcessHandle(IntPtr.Zero, ownsHandle: false),
            new AntigravityNativeMethods.SafeJobHandle(IntPtr.Zero),
            output,
            error);
        try
        {
            Assert.Equal(
                AntigravityProcessWaitOutcome.Failed,
                await launcher.WaitForExitAsync(TimeSpan.FromMilliseconds(1)));
            // A null job handle queries the calling process's job. It can report active
            // processes or a query failure, but it must never look like an empty owned tree.
            Assert.NotEqual(
                AntigravityTreeWaitOutcome.Empty,
                await launcher.AwaitTreeAsync(TimeSpan.FromMilliseconds(1)));
            Assert.False(launcher.TerminateTree());
            Assert.False(launcher.TryGetExitCode(out _));
        }
        finally
        {
            await launcher.DisposeAsync();
        }
    }

    private static WindowsAntigravityProcessLauncher Start(string mode)
    {
        Environment.SetEnvironmentVariable("BJU_ANTIGRAVITY_FAKE_MODE", mode);
        var process = WindowsAntigravityProcessLauncher.TryStart(
            ChildPath,
            out var containmentUnverified);
        if (process is null || containmentUnverified)
        {
            throw new InvalidOperationException("The fake child did not start cleanly.");
        }

        return process;
    }

    private static void ResetMode() =>
        Environment.SetEnvironmentVariable("BJU_ANTIGRAVITY_FAKE_MODE", null);

    private static async Task AssertNoOwnedChildAsync()
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(5))
        {
            var remaining = Process.GetProcessesByName(ChildName);
            if (remaining.Length == 0)
            {
                return;
            }

            foreach (var process in remaining)
            {
                process.Dispose();
            }

            await Task.Delay(50);
        }

        var stubborn = Process.GetProcessesByName(ChildName);
        try
        {
            Assert.Empty(stubborn);
        }
        finally
        {
            foreach (var process in stubborn)
            {
                process.Kill(entireProcessTree: true);
                process.Dispose();
            }
        }
    }
}
