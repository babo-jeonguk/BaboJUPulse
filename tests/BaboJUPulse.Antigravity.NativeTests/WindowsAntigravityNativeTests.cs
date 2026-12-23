using System.Diagnostics;
using System.IO;
using System.Text;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Antigravity;
using BaboJUPulse.Infrastructure.Antigravity;

namespace BaboJUPulse.Antigravity.NativeTests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class WindowsNativeFixture
{
    public const string Name = "Windows Antigravity native";
}

[Collection(WindowsNativeFixture.Name)]
public sealed class WindowsAntigravityNativeTests
{
    private const string ChildName = "BaboJUPulse.Antigravity.TestChild";
    private static string ChildPath => Path.Combine(AppContext.BaseDirectory, ChildName + ".exe");

    [Fact]
    public async Task FixedPrintModeChildReturnsBoundedStandardOutput()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var result = await RunAsync("success");

        Assert.Equal(AntigravityCliRunOutcome.Success, result.Outcome);
        Assert.False(result.StandardOutput.IsEmpty);
        Assert.Contains("\"status\":\"SUCCESS\"", Encoding.UTF8.GetString(result.StandardOutput.Span));
    }

    [Fact]
    public async Task NonZeroExitIsAnExplicitFailure()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Equal(AntigravityCliRunOutcome.ExitFailure, (await RunAsync("fail")).Outcome);
    }

    [Fact]
    public async Task OutputOverThePerStreamBoundIsRejected()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Equal(
            AntigravityCliRunOutcome.OutputLimitExceeded,
            (await RunAsync("overflow")).Outcome);
    }

    [Fact]
    public async Task ErrorStreamOverTheBoundIsRejectedAndNotSurfaced()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var result = await RunAsync("stderr_overflow");
        Assert.Equal(AntigravityCliRunOutcome.OutputLimitExceeded, result.Outcome);
        Assert.True(result.StandardOutput.IsEmpty);
    }

    [Fact]
    public async Task InvalidUtf8IsRejectedByTheSharedParser()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var result = await RunAsync("badutf8");
        Assert.Equal(AntigravityCliRunOutcome.Success, result.Outcome);
        Assert.Equal(
            QuotaFailureKind.Malformed,
            AntigravityManualUsageParser.Parse(result.StandardOutput.Span).Failure);
    }

    [Fact]
    public async Task CancellationTerminatesTheOwnedTree()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        var result = await RunAsync("timeout", cancellation.Token);
        Assert.Equal(AntigravityCliRunOutcome.Cancelled, result.Outcome);
        await AssertNoOwnedChildAsync();
    }

    [Fact]
    public async Task ParentExitWithBlockedDescendantIsNotSuccessAndLeavesNoOrphan()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var result = await RunAsync("nested");
        Assert.Equal(AntigravityCliRunOutcome.TimedOut, result.Outcome);
        Assert.False(result.ContainmentUnverified);
        Assert.True(result.StandardOutput.IsEmpty);
        await AssertNoOwnedChildAsync();
    }

    [Fact]
    public async Task NestedChildThatCompletesNaturallyWithinTheDeadlineIsSuccess()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var result = await RunAsync("nested_natural");
        Assert.Equal(AntigravityCliRunOutcome.Success, result.Outcome);
        Assert.False(result.ContainmentUnverified);
        await AssertNoOwnedChildAsync();
    }

    [Fact]
    public async Task DeadlineTerminatesANonCooperativeChild()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var watch = Stopwatch.StartNew();
        var result = await RunAsync("timeout");
        watch.Stop();
        Assert.Equal(AntigravityCliRunOutcome.TimedOut, result.Outcome);
        Assert.True(watch.Elapsed >= TimeSpan.FromSeconds(17));
        await AssertNoOwnedChildAsync();
    }

    [Fact]
    public void ScriptAndMissingTargetsAreRejectedWithoutExecution()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var probe = new WindowsAntigravityCliExecutableProbe();
        var script = Path.Combine(AppContext.BaseDirectory, "script.cmd");
        File.WriteAllText(script, "echo no");
        Assert.Equal(
            AntigravityCliRejection.PathInvalid,
            probe.Inspect(script).Rejection);
        Assert.Equal(
            AntigravityCliRejection.PathInvalid,
            probe.Inspect(Path.Combine(AppContext.BaseDirectory, "missing.exe")).Rejection);
    }

    [Fact]
    public void AuthenticodeExtractsTheSignerSubjectFromASignedSystemBinary()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var candidates = new[]
        {
            Path.Combine(programFiles, "Git", "cmd", "git.exe"),
            Path.Combine(programFiles, "Git", "mingw64", "bin", "git.exe"),
            Path.Combine(programFiles, "dotnet", "dotnet.exe"),
        };
        var signed = candidates.FirstOrDefault(File.Exists);
        Assert.NotNull(signed);
        if (signed is null)
        {
            return;
        }

        var trusted = WindowsAuthenticode.HasTrustedGoogleSigner(signed, out var rejection);

        Assert.False(trusted);
        Assert.Equal(AntigravityCliRejection.PublisherUntrusted, rejection);
    }

    [Fact]
    public void UnsignedChildIsRejectedAsASignatureFailure()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var trusted = WindowsAuthenticode.HasTrustedGoogleSigner(ChildPath, out var rejection);

        Assert.False(trusted);
        Assert.Equal(AntigravityCliRejection.SignatureInvalid, rejection);
    }

    [Fact]
    public async Task PreflightDetectsAnOrdinaryAntigravityNamedProcess()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var agy = Path.Combine(AppContext.BaseDirectory, "agy.exe");
        File.Copy(ChildPath, agy, overwrite: true);
        var start = new ProcessStartInfo(agy)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        start.Environment["BJU_ANTIGRAVITY_FAKE_MODE"] = "timeout";
        using var process = Process.Start(start);
        Assert.NotNull(process);
        try
        {
            await Task.Delay(500);
            Assert.Equal(
                AntigravityProcessPreflightOutcome.ProcessDetected,
                new WindowsAntigravityProcessPreflight().Inspect(agy));
        }
        finally
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
        }
    }

    private static WindowsAntigravityCliRunner Runner() => new();

    private static Task<AntigravityCliRunResult> RunAsync(string mode) =>
        RunAsync(mode, CancellationToken.None);

    private static async Task<AntigravityCliRunResult> RunAsync(
        string mode,
        CancellationToken cancellationToken)
    {
        var previousMode = Environment.GetEnvironmentVariable("BJU_ANTIGRAVITY_FAKE_MODE");
        Environment.SetEnvironmentVariable("BJU_ANTIGRAVITY_FAKE_MODE", mode);
        try
        {
            return await Runner().RunAsync(ChildPath, cancellationToken);
        }
        finally
        {
            Environment.SetEnvironmentVariable("BJU_ANTIGRAVITY_FAKE_MODE", previousMode);
        }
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
}
