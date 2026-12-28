using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using BaboJUPulse.Tray.AccountComposition.Antigravity;
using Microsoft.Win32.SafeHandles;

namespace BaboJUPulse.Antigravity.NativeTests;

[Collection(WindowsNativeFixture.Name)]
public sealed class WindowsAntigravityProcessLauncherTests
{
    private const string ChildName = "BaboJUPulse.Antigravity.TestChild";
    private const string DriveName = "=Q:";
    private const string DriveValue = "Q:\\bju-synthetic";
    private const string InheritedDriveValue = "Q:\\bju-inherited";
    private const string SentinelName = "BJU_ANTIGRAVITY_FAKE_SENTINEL_Ü";
    private const string SentinelValue = "sentinel=값";
    private const string InheritedSentinelValue = "inherited=값";
    private const string AutoUpdateVariable = "AGY_CLI_DISABLE_AUTO_UPDATE";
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

        using var mode = new ChildModeScope("success");
        var process = Start();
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
        }
    }

    [Fact]
    public async Task ChildReceivesDisabledAutoUpdateAndSentinelWithoutChangingParent()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var inheritedDrive = CaptureEnvironmentEntry(DriveName);
        using (var outer = new NativeEnvironmentScope())
        {
            outer.Set(AutoUpdateVariable, "true");
            outer.Set(SentinelName, InheritedSentinelValue);
            outer.SetSpecial(DriveName, InheritedDriveValue);

            await RunEnvironmentChildCheckAsync(injectFailure: false);
            Assert.Equal("true", Environment.GetEnvironmentVariable(AutoUpdateVariable));
            Assert.Equal(InheritedSentinelValue, Environment.GetEnvironmentVariable(SentinelName));
            Assert.Equal(InheritedDriveValue, CaptureEnvironmentEntry(DriveName).Value);

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => RunEnvironmentChildCheckAsync(injectFailure: true));
            Assert.Equal(InheritedDriveValue, CaptureEnvironmentEntry(DriveName).Value);

            using (var absent = new NativeEnvironmentScope())
            {
                absent.ClearSpecial(DriveName);
                Assert.False(CaptureEnvironmentEntry(DriveName).Found);
                await RunEnvironmentChildCheckAsync(injectFailure: false);
                Assert.False(CaptureEnvironmentEntry(DriveName).Found);
            }

            Assert.Equal(InheritedDriveValue, CaptureEnvironmentEntry(DriveName).Value);
        }

        var restoredDrive = CaptureEnvironmentEntry(DriveName);
        Assert.True(
            inheritedDrive.Found == restoredDrive.Found &&
            string.Equals(inheritedDrive.Value, restoredDrive.Value, StringComparison.Ordinal),
            "The inherited drive environment entry was not restored.");
    }

    [Fact]
    public async Task TimeoutIsReportedAndTerminationIsAwaited()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var mode = new ChildModeScope("timeout");
        var process = Start();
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

        using var mode = new ChildModeScope("timeout");
        var process = Start();
        Assert.NotNull(process);
        var wait = process.WaitForExitAsync(TimeSpan.FromSeconds(10));
        await Task.Delay(100);
        await process.DisposeAsync();

        Assert.Equal(AntigravityProcessWaitOutcome.Signaled, await wait);

        await Task.Delay(500);
        await AssertNoOwnedChildAsync();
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

    private static async Task RunEnvironmentChildCheckAsync(bool injectFailure)
    {
        using var environment = new NativeEnvironmentScope();
        environment.Set(AutoUpdateVariable, "false");
        environment.Set(SentinelName, SentinelValue);
        environment.SetSpecial(DriveName, DriveValue);
        using var mode = new ChildModeScope("environment");
        var process = Start();
        Assert.NotNull(process);
        try
        {
            Assert.Equal(
                AntigravityProcessWaitOutcome.Signaled,
                await process.WaitForExitAsync(TimeSpan.FromSeconds(5)));
            Assert.True(process.TryGetExitCode(out var exitCode));
            Assert.Equal(0u, exitCode);
            Assert.Equal("false", Environment.GetEnvironmentVariable(AutoUpdateVariable));
            Assert.Equal(SentinelValue, Environment.GetEnvironmentVariable(SentinelName));
            Assert.Equal(DriveValue, CaptureEnvironmentEntry(DriveName).Value);
        }
        finally
        {
            await process.DisposeAsync();
        }

        if (injectFailure)
        {
            throw new InvalidOperationException("Injected environment test-body failure.");
        }
    }

    private static SpecialEnvironmentEntry CaptureEnvironmentEntry(string name)
    {
        if (!AntigravityNativeMethods.TryReadCurrentEnvironmentBlock(out var block))
        {
            throw new InvalidOperationException("The current environment block could not be read.");
        }

        var content = new string(block);
        foreach (var segment in content.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var separatorAfterFirst = segment.Length > 1 ? segment.IndexOf('=', 1) : -1;
            if (separatorAfterFirst > 0 &&
                string.Equals(segment[..separatorAfterFirst], name, StringComparison.OrdinalIgnoreCase))
            {
                return new SpecialEnvironmentEntry(true, segment[(separatorAfterFirst + 1)..]);
            }
        }

        return new SpecialEnvironmentEntry(false, null);
    }

    private static WindowsAntigravityProcessLauncher Start()
    {
        var process = WindowsAntigravityProcessLauncher.TryStart(
            ChildPath,
            out var containmentUnverified);
        if (process is null || containmentUnverified)
        {
            throw new InvalidOperationException("The fake child did not start cleanly.");
        }

        return process;
    }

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

    private readonly record struct SpecialEnvironmentEntry(bool Found, string? Value);

    private sealed class ChildModeScope : IDisposable
    {
        private const string ModeVariable = "BJU_ANTIGRAVITY_FAKE_MODE";
        private readonly string? _previous;
        private bool _disposed;

        internal ChildModeScope(string mode)
        {
            _previous = Environment.GetEnvironmentVariable(ModeVariable);
            Environment.SetEnvironmentVariable(ModeVariable, mode);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Environment.SetEnvironmentVariable(ModeVariable, _previous);
        }
    }

    private sealed class NativeEnvironmentScope : IDisposable
    {
        private readonly HashSet<string> _captured = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<Action> _restore = [];
        private bool _disposed;

        internal void Set(string name, string? value)
        {
            CaptureNormal(name);
            Environment.SetEnvironmentVariable(name, value);
        }

        internal void SetSpecial(string name, string value)
        {
            CaptureSpecial(name);
            if (!SetEnvironmentVariable(name, value))
            {
                throw new InvalidOperationException("The test environment entry could not be set.");
            }
        }

        internal void ClearSpecial(string name)
        {
            CaptureSpecial(name);
            if (!SetEnvironmentVariable(name, null))
            {
                throw new InvalidOperationException("The test environment entry could not be cleared.");
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            RestoreAll(_restore.Count - 1);
        }

        private void RestoreAll(int index)
        {
            if (index < 0)
            {
                return;
            }

            try
            {
                _restore[index]();
            }
            finally
            {
                RestoreAll(index - 1);
            }
        }

        private void CaptureNormal(string name)
        {
            if (_captured.Contains(name))
            {
                return;
            }

            var previous = Environment.GetEnvironmentVariable(name);
            _captured.Add(name);
            _restore.Add(() => Environment.SetEnvironmentVariable(name, previous));
        }

        private void CaptureSpecial(string name)
        {
            if (_captured.Contains(name))
            {
                return;
            }

            var previous = CaptureEnvironmentEntry(name);
            _captured.Add(name);
            _restore.Add(() =>
            {
                if (!SetEnvironmentVariable(name, previous.Found ? previous.Value : null))
                {
                    throw new InvalidOperationException("The test environment entry could not be restored.");
                }
            });
        }
    }
}
