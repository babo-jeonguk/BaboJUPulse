using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class CodexQuotaProviderTests
{
    [Fact]
    public async Task EnrollmentVerifiesSubscriptionIdentityAndReturnsPlan()
    {
        using var home = new CodexTestSupport.TempCodexHome("normal");

        var result = await CodexTestSupport.EnrollAsync(home);

        Assert.True(result.IsSuccess);
        var enrollment = result.Enrollment;
        Assert.NotNull(enrollment);
        Assert.Equal(CodexTestSupport.Codex, enrollment.ProviderId);
        Assert.Equal("Plus", enrollment.PlanLabel);
        Assert.Equal("Codex app-server", enrollment.Source.InterfaceName);
        Assert.Equal("codex-cli 0.172.0", enrollment.Source.InterfaceVersion);
        Assert.DoesNotContain("user-1", enrollment.BindingMaterial.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MatchingBindingReturnsQuotaWindowsAndBankedResets()
    {
        using var home = new CodexTestSupport.TempCodexHome("normal");
        var enrollment = await CodexTestSupport.RequireEnrollmentAsync(home);

        var result = await CodexTestSupport.ReadAsync(home, enrollment);

        Assert.True(result.IsSuccess);
        var observation = result.Observation;
        Assert.NotNull(observation);
        Assert.Equal(3, observation.Windows.Count);
        Assert.Contains(observation.Windows, window => window.Key == "codex:primary");
        Assert.Contains(observation.Windows, window => window.Key == "codex:secondary");
        Assert.Contains(observation.Windows, window => window.Key == "other:primary");
        var primary = Assert.Single(observation.Windows, window => window.Key == "codex:primary");
        Assert.Equal(25m, primary.Value);
        Assert.Equal(TimeSpan.FromHours(5), primary.Duration);
        Assert.NotNull(primary.ResetsAt);
        Assert.Equal(TimeSpan.Zero, primary.ResetsAt.Value.Offset);
        Assert.Equal(2, observation.BankedResets?.AvailableCount);
        Assert.Null(observation.BankedResets?.EarliestExpiry);
        Assert.Equal("Plus", observation.PlanLabel);
    }

    [Fact]
    public async Task DifferentProviderIdentityFailsBindingVerification()
    {
        using var home = new CodexTestSupport.TempCodexHome("normal");
        var enrollment = await CodexTestSupport.RequireEnrollmentAsync(home);
        using var alternateHome = new CodexTestSupport.TempCodexHome("alternate");

        var result = await CodexTestSupport.ReadAsync(alternateHome, enrollment);

        Assert.Equal(QuotaFailureKind.AccountMismatch, result.Failure?.Kind);
    }

    [Fact]
    public async Task OverlongPlanLabelIsBoundedInsteadOfFaultingTheRead()
    {
        using var home = new CodexTestSupport.TempCodexHome("longplan");

        var result = await CodexTestSupport.EnrollAsync(home);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Enrollment?.PlanLabel);
        Assert.True(result.Enrollment.PlanLabel.Length <= 64);
    }

    [Fact]
    public async Task SameUserWithDifferentBackendAccountFailsBinding()
    {
        using var home = new CodexTestSupport.TempCodexHome("normal");
        var enrollment = await CodexTestSupport.RequireEnrollmentAsync(home);
        using var otherWorkspaceHome = new CodexTestSupport.TempCodexHome("sameuserotheraccount");

        var result = await CodexTestSupport.ReadAsync(otherWorkspaceHome, enrollment);

        Assert.Equal(QuotaFailureKind.AccountMismatch, result.Failure?.Kind);
    }

    [Fact]
    public async Task EmptyKeyedViewIsPreferredOverLegacyMirror()
    {
        using var home = new CodexTestSupport.TempCodexHome("emptykeyed");
        var enrollment = await CodexTestSupport.RequireEnrollmentAsync(home);

        var result = await CodexTestSupport.ReadAsync(home, enrollment);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Observation?.Windows ?? Array.Empty<QuotaWindow>());
    }

    [Fact]
    public async Task ZeroBankedCountIsValidAndAbsentSummaryIsUnavailable()
    {
        using var zeroHome = new CodexTestSupport.TempCodexHome("zeroreset");
        var zeroEnrollment = await CodexTestSupport.RequireEnrollmentAsync(zeroHome);
        var zero = await CodexTestSupport.ReadAsync(zeroHome, zeroEnrollment);
        Assert.Equal(0, zero.Observation?.BankedResets?.AvailableCount);

        using var absentHome = new CodexTestSupport.TempCodexHome("nobanked");
        var absentEnrollment = await CodexTestSupport.RequireEnrollmentAsync(absentHome);
        var absent = await CodexTestSupport.ReadAsync(absentHome, absentEnrollment);
        Assert.Null(absent.Observation?.BankedResets);
    }

    [Fact]
    public async Task InvalidOptionalResetAndDurationAreOmittedWithoutDiscardingWindow()
    {
        using var home = new CodexTestSupport.TempCodexHome("badreset");
        var enrollment = await CodexTestSupport.RequireEnrollmentAsync(home);

        var result = await CodexTestSupport.ReadAsync(home, enrollment);

        Assert.True(result.IsSuccess);
        var window = Assert.Single(result.Observation?.Windows ?? Array.Empty<QuotaWindow>());
        Assert.Equal(12m, window.Value);
        Assert.Null(window.ResetsAt);
        Assert.Null(window.Duration);
    }

    [Fact]
    public async Task UnexpectedServerRequestIsAnsweredWithoutExecutingAnAction()
    {
        using var home = new CodexTestSupport.TempCodexHome("serverrequest");
        var enrollment = await CodexTestSupport.RequireEnrollmentAsync(home);

        var result = await CodexTestSupport.ReadAsync(home, enrollment);

        Assert.True(result.IsSuccess);
        var responsePath = Path.Combine(home.Path, "server-request-response.txt");
        Assert.True(File.Exists(responsePath));
        Assert.Equal("error", await File.ReadAllTextAsync(responsePath));
    }

    [Fact]
    public async Task NormalReadUsesOnlyAllowlistedMethodsAndCleansUpTheChild()
    {
        using var home = new CodexTestSupport.TempCodexHome("normal");
        var enrollment = await CodexTestSupport.RequireEnrollmentAsync(home);

        var result = await CodexTestSupport.ReadAsync(home, enrollment);

        Assert.True(result.IsSuccess);
        var methods = await File.ReadAllLinesAsync(Path.Combine(home.Path, "methods.txt"));
        var allowed = new HashSet<string>(StringComparer.Ordinal)
        {
            "initialize",
            "initialized",
            "account/read",
            "account/rateLimits/read",
        };
        Assert.All(methods, method => Assert.Contains(method, allowed));
        await CodexTestSupport.AssertProcessGoneAsync(home.Path);
    }

    [Fact]
    public async Task WorkspaceRoutingReadyNotificationDoesNotRejectTheSameOwner()
    {
        using var home = new CodexTestSupport.TempCodexHome("workspacerouting");
        var enrollment = await CodexTestSupport.RequireEnrollmentAsync(home);

        var result = await CodexTestSupport.ReadAsync(home, enrollment);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Observation?.Windows.Count);
    }

    [Fact]
    public async Task SparseQuotaNotificationIsIgnoredAsASnapshot()
    {
        using var home = new CodexTestSupport.TempCodexHome("sparse");
        var enrollment = await CodexTestSupport.RequireEnrollmentAsync(home);

        var result = await CodexTestSupport.ReadAsync(home, enrollment);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Observation?.Windows.Count);
    }

    [Fact]
    public async Task StderrFloodIsDrainedWithoutChangingTheResult()
    {
        using var home = new CodexTestSupport.TempCodexHome("stderrflood");
        var enrollment = await CodexTestSupport.RequireEnrollmentAsync(home);

        var result = await CodexTestSupport.ReadAsync(home, enrollment);

        Assert.True(result.IsSuccess);
    }
}
