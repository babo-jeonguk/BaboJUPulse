using System.IO;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Codex;

namespace BaboJUPulse.Core.Tests;

public sealed class CodexQuotaFailureTests
{
    [Theory]
    [InlineData("signedout", QuotaFailureKind.AuthRequired)]
    [InlineData("apikey", QuotaFailureKind.Unsupported)]
    [InlineData("missinguser", QuotaFailureKind.AccountMismatch)]
    [InlineData("missingaccountid", QuotaFailureKind.AccountMismatch)]
    [InlineData("mismatch", QuotaFailureKind.AccountMismatch)]
    [InlineData("accountchange", QuotaFailureKind.AccountMismatch)]
    [InlineData("linux", QuotaFailureKind.Unsupported)]
    [InlineData("badpercent", QuotaFailureKind.Malformed)]
    [InlineData("duplicatebucket", QuotaFailureKind.Malformed)]
    [InlineData("oversize", QuotaFailureKind.Malformed)]
    [InlineData("malformed", QuotaFailureKind.Malformed)]
    [InlineData("exit", QuotaFailureKind.Transient)]
    public async Task FailureModesAreExplicitAndProviderIndependent(string mode, QuotaFailureKind expected)
    {
        using var home = new CodexTestSupport.TempCodexHome(mode);

        var result = await CodexTestSupport.EnrollAsync(home);

        Assert.Equal(expected, result.Failure?.Kind);
    }

    [Fact]
    public async Task ConsentIsRequiredBeforeAnyProviderProcessStarts()
    {
        using var home = new CodexTestSupport.TempCodexHome("normal");

        var attempt = await CodexEnrollmentProbe.TryPrepareAsync(
            CodexTestSupport.CreateInput(home, consentGranted: false),
            TimeProvider.System,
            CancellationToken.None);

        Assert.NotNull(attempt.Failure);
        Assert.False(File.Exists(Path.Combine(home.Path, "pid.txt")));
    }

    [Fact]
    public async Task TimeoutReturnsTransientAndTerminatesTheOwnedChild()
    {
        using var home = new CodexTestSupport.TempCodexHome("hang");
        var options = CodexTestSupport.CreateOptions(home, operationTimeout: TimeSpan.FromMilliseconds(300));
        var provider = new CodexQuotaProvider(options, TimeProvider.System);

        var result = await provider.EnrollAsync(CancellationToken.None);

        Assert.Equal(QuotaFailureKind.Transient, result.Failure?.Kind);
        await CodexTestSupport.AssertProcessGoneAsync(home.Path);
    }

    [Fact]
    public async Task CancellationTerminatesTheOwnedChild()
    {
        using var normalHome = new CodexTestSupport.TempCodexHome("normal");
        var enrollment = await CodexTestSupport.RequireEnrollmentAsync(normalHome);
        using var hangHome = new CodexTestSupport.TempCodexHome("hangread");
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CodexTestSupport.ReadAsync(hangHome, enrollment, cancellation.Token));

        await CodexTestSupport.AssertProcessGoneAsync(hangHome.Path);
    }

    [Fact]
    public async Task ShellAndWslExecutableNamesAreRejected()
    {
        using var home = new CodexTestSupport.TempCodexHome("normal");
        var wslPath = Path.Combine(home.Path, "wsl.exe");
        await File.WriteAllTextAsync(wslPath, string.Empty);

        Assert.Throws<ArgumentException>(() => new CodexProviderOptions(wslPath, home.Path));
    }

    [Fact]
    public void RelativeExecutablePathIsRejected()
    {
        Assert.Throws<ArgumentException>(() => new CodexProviderOptions("codex.exe"));
    }
}
