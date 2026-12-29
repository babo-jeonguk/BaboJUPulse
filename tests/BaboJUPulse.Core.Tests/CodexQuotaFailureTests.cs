using BaboJUPulse.Core.Providers.Codex;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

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
        using var home = new TempCodexHome(mode);

        var result = await CodexTestSupport.EnrollAsync(home);

        Assert.Equal(expected, result.Failure?.Kind);
    }

    [Fact]
    public async Task ConsentIsRequiredBeforeAnyProviderProcessStarts()
    {
        using var home = new TempCodexHome("normal");

        var composition = new CodexProviderComposition(TimeProvider.System);
        var result = await composition.EnrollAsync(
            CodexTestSupport.CreateRequest(home, consentGranted: false),
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.False(File.Exists(Path.Combine(home.Path, "pid.txt")));
    }

    [Fact]
    public async Task TimeoutReturnsTransientAndTerminatesTheOwnedChild()
    {
        using var home = new TempCodexHome("hang");
        var options = CodexTestSupport.CreateOptions(home, operationTimeout: TimeSpan.FromMilliseconds(300));
        var provider = new CodexQuotaProvider(options, TimeProvider.System);

        var result = await provider.EnrollAsync(CancellationToken.None);

        Assert.Equal(QuotaFailureKind.Transient, result.Failure?.Kind);
        await CodexProcessTestSupport.AssertProcessGoneAsync(home.Path);
    }

    [Fact]
    public async Task CancellationTerminatesTheOwnedChild()
    {
        using var normalHome = new TempCodexHome("normal");
        var enrollment = await CodexTestSupport.RequireEnrollmentAsync(normalHome);
        using var hangHome = new TempCodexHome("hangread");
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CodexTestSupport.ReadAsync(hangHome, enrollment, cancellation.Token));

        await CodexProcessTestSupport.AssertProcessGoneAsync(hangHome.Path);
    }

    [Theory]
    [InlineData("wsl.exe")]
    [InlineData("cmd.exe")]
    [InlineData("powershell.exe")]
    [InlineData("pwsh.exe")]
    [InlineData("bash.exe")]
    [InlineData("sh.exe")]
    [InlineData("dash.exe")]
    [InlineData("zsh.exe")]
    public async Task ShellAndWslExecutableNamesAreRejected(string name)
    {
        using var home = new TempCodexHome("normal");
        var path = Path.Combine(home.Path, name);
        await File.WriteAllTextAsync(path, string.Empty);

        Assert.Throws<ArgumentException>(() => new CodexProviderOptions(path, home.Path));
    }

    [Fact]
    public void RelativeExecutablePathIsRejected()
    {
        Assert.Throws<ArgumentException>(() => new CodexProviderOptions("codex.exe"));
    }
}
