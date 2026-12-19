using System.Text;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Antigravity;

namespace BaboJUPulse.Core.Tests;

public sealed class AntigravityManualProviderTests
{
    internal const string ExecutablePath = @"C:\Antigravity\antigravity.exe";
    internal const string Digest = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    internal static readonly DateTimeOffset Start =
        new(2026, 12, 10, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task SuccessMapsWindowsWithLocalAcquisitionTimeOnly()
    {
        using var harness = new ManualProviderHarness();
        harness.Runner.Output = Encoding.UTF8.GetBytes(SuccessJson());

        var result = await harness.Provider.ReadQuotaAsync(harness.Account, CancellationToken.None);

        Assert.True(result.IsSuccess);
        AssertObservation(result.Observation);
        Assert.Equal(1, harness.Runner.Calls);
        Assert.Equal(ExecutablePath, harness.Runner.ExecutablePath);
    }

    [Fact]
    public void CommandLineContainsOnlyTheFixedPrintModeArguments()
    {
        Assert.Equal(
            ["-p", "/usage", "--output-format", "json"],
            AntigravityManualCommandLine.Arguments);
        Assert.Equal(
            "\"C:\\Antigravity\\antigravity.exe\" -p /usage --output-format json",
            AntigravityManualCommandLine.Build(@"C:\Antigravity\antigravity.exe"));
    }

    private static void AssertObservation(QuotaObservation? observation)
    {
        Assert.NotNull(observation);
        Assert.Equal(Start, observation.AcquiredAt);
        Assert.Equal(Start, observation.ObservedAt);
        Assert.Equal(QuotaObservationTimeBasis.AcquisitionFallback, observation.TimeBasis);
        Assert.Equal(QuotaDeliveryMode.OnDemand, observation.Source.DeliveryMode);
        Assert.Equal("9.9.9", observation.Source.InterfaceVersion);
        Assert.Single(observation.Windows);
        Assert.Equal(50m, observation.Windows[0].Value);
        Assert.Null(observation.Windows[0].Duration);
    }

    [Fact]
    public async Task UnknownVersionMetadataRunsWithoutReleaseCatalog()
    {
        using var harness = new ManualProviderHarness();
        harness.Probe.Version = "99.1.7-custom";
        harness.Runner.Output = Encoding.UTF8.GetBytes(SuccessJson());

        var result = await harness.Provider.ReadQuotaAsync(harness.Account, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("99.1.7-custom", result.Observation?.Source.InterfaceVersion);
        Assert.Equal(1, harness.Runner.Calls);
    }

    [Fact]
    public async Task AbsentVersionMetadataRunsAndLeavesVersionUnavailable()
    {
        using var harness = new ManualProviderHarness();
        harness.Probe.Version = null;
        harness.Runner.Output = Encoding.UTF8.GetBytes(SuccessJson());

        var result = await harness.Provider.ReadQuotaAsync(harness.Account, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Observation?.Source.InterfaceVersion);
        Assert.Equal(1, harness.Runner.Calls);
    }

    [Fact]
    public async Task ChangedExecutableDigestFailsClosedWithoutRunning()
    {
        using var harness = new ManualProviderHarness();
        harness.Probe.Digest = new string('f', 64);

        var result = await harness.Provider.ReadQuotaAsync(harness.Account, CancellationToken.None);

        Assert.Equal(QuotaFailureKind.ExecutableRejected, result.Failure?.Kind);
        Assert.Equal(0, harness.Runner.Calls);
    }

    [Fact]
    public async Task ChangedExecutablePathFailsClosedWithoutRunning()
    {
        using var harness = new ManualProviderHarness();
        harness.Probe.CanonicalPath = @"C:\Other\antigravity.exe";

        var result = await harness.Provider.ReadQuotaAsync(harness.Account, CancellationToken.None);

        Assert.Equal(QuotaFailureKind.ExecutableRejected, result.Failure?.Kind);
        Assert.Equal(0, harness.Runner.Calls);
    }

    [Fact]
    public async Task ReplacementAfterApprovalRequiresRenewedApprovalBeforeAnotherRun()
    {
        using var harness = new ManualProviderHarness();
        harness.Runner.Output = Encoding.UTF8.GetBytes(SuccessJson());
        var first = await harness.Provider.ReadQuotaAsync(harness.Account, CancellationToken.None);
        Assert.True(first.IsSuccess);

        harness.Probe.Digest = new string('f', 64);
        var second = await harness.Provider.ReadQuotaAsync(harness.Account, CancellationToken.None);

        Assert.Equal(QuotaFailureKind.ExecutableRejected, second.Failure?.Kind);
        Assert.Equal(1, harness.Runner.Calls);
    }

    [Fact]
    public async Task LegacyVersionSettingDoesNotRestrictExecution()
    {
        using var harness = new ManualProviderHarness(includeLegacyVersion: true);
        harness.Runner.Output = Encoding.UTF8.GetBytes(SuccessJson());

        var result = await harness.Provider.ReadQuotaAsync(harness.Account, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, harness.Runner.Calls);
    }

    [Theory]
    [InlineData(AntigravityProcessPreflightOutcome.ProcessDetected)]
    [InlineData(AntigravityProcessPreflightOutcome.Indeterminate)]
    public async Task PreflightRefusalStopsBeforeLaunch(
        AntigravityProcessPreflightOutcome outcome)
    {
        using var harness = new ManualProviderHarness();
        harness.Preflight.Outcome = outcome;

        var result = await harness.Provider.ReadQuotaAsync(harness.Account, CancellationToken.None);

        Assert.Equal(QuotaFailureKind.PreflightRejected, result.Failure?.Kind);
        Assert.Equal(0, harness.Runner.Calls);
    }

    [Theory]
    [InlineData(AntigravityCliRunOutcome.LaunchFailed)]
    [InlineData(AntigravityCliRunOutcome.ExitFailure)]
    [InlineData(AntigravityCliRunOutcome.TimedOut)]
    [InlineData(AntigravityCliRunOutcome.OutputLimitExceeded)]
    [InlineData(AntigravityCliRunOutcome.Cancelled)]
    [InlineData(AntigravityCliRunOutcome.StreamFailure)]
    [InlineData(AntigravityCliRunOutcome.ProcessStateFailure)]
    public async Task ProcessFailureIsAProviderErrorNotZeroQuota(
        AntigravityCliRunOutcome outcome)
    {
        using var harness = new ManualProviderHarness();
        harness.Runner.Outcome = outcome;

        var result = await harness.Provider.ReadQuotaAsync(harness.Account, CancellationToken.None);

        Assert.Equal(QuotaFailureKind.ProviderError, result.Failure?.Kind);
        Assert.Null(result.Observation);
    }

    [Fact]
    public async Task UnverifiedContainmentIsAProviderErrorNotAnObservation()
    {
        using var harness = new ManualProviderHarness();
        harness.Runner.Output = Encoding.UTF8.GetBytes(SuccessJson());
        harness.Runner.ContainmentUnverified = true;

        var result = await harness.Provider.ReadQuotaAsync(harness.Account, CancellationToken.None);

        Assert.Equal(QuotaFailureKind.ProviderError, result.Failure?.Kind);
        Assert.Null(result.Observation);
    }

    [Fact]
    public async Task ProcessStateMayChangeAfterTheBestEffortPreflight()
    {
        using var harness = new ManualProviderHarness();
        harness.Runner.Output = Encoding.UTF8.GetBytes(SuccessJson());
        harness.Preflight.AfterInspect = () =>
            harness.Preflight.Outcome = AntigravityProcessPreflightOutcome.ProcessDetected;

        var result = await harness.Provider.ReadQuotaAsync(harness.Account, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, harness.Runner.Calls);
        Assert.Equal(
            AntigravityProcessPreflightOutcome.ProcessDetected,
            harness.Preflight.Outcome);
    }

    [Fact]
    public async Task MalformedStructuredResultIsNotZeroQuota()
    {
        using var harness = new ManualProviderHarness();
        harness.Runner.Output = Encoding.UTF8.GetBytes("{\"status\":\"SUCCESS\"}");

        var result = await harness.Provider.ReadQuotaAsync(harness.Account, CancellationToken.None);

        Assert.Equal(QuotaFailureKind.Unsupported, result.Failure?.Kind);
        Assert.Null(result.Observation);
    }

    [Fact]
    public async Task WrongAuthorizationKindIsRejectedWithoutInspection()
    {
        using var harness = new ManualProviderHarness();
        var account = new QuotaAccount(
            new QuotaAccountId(harness.Account.AccountId.Value),
            new ProviderId("antigravity"),
            "Manual",
            QuotaAuthorizationKind.LocalCapture);

        var result = await harness.Provider.ReadQuotaAsync(account, CancellationToken.None);

        Assert.Equal(QuotaFailureKind.Unsupported, result.Failure?.Kind);
        Assert.Equal(0, harness.Runner.Calls);
    }

    private static string SuccessJson() =>
        "{\"status\":\"SUCCESS\",\"command\":{\"name\":\"usage\",\"data\":{\"groups\":[" +
        "{\"name\":\"Gemini\",\"buckets\":[" +
        "{\"id\":\"primary\",\"name\":\"Remaining\",\"window\":\"5h\",\"remaining_fraction\":0.5,\"reset_time\":\"2026-12-10T12:00:00Z\"}" +
        "]}]}}}";
}

internal sealed class ManualProviderHarness : IDisposable
{
    private readonly AntigravityManualCliComposition _composition;

    internal ManualProviderHarness(bool includeLegacyVersion = false)
    {
        Account = CreateAccount();
        Configuration = CreateConfiguration(Account, includeLegacyVersion);
        _composition = CreateComposition(Probe, Preflight, Runner);
        Provider = _composition.CreateProvider(Configuration);
    }

    private static QuotaAccount CreateAccount() =>
        new(
            QuotaAccountId.New(),
            new ProviderId("antigravity"),
            "Manual",
            QuotaAuthorizationKind.DelegatedProviderLogin);

    private static AccountConfiguration CreateConfiguration(
        QuotaAccount account,
        bool includeLegacyVersion)
    {
        var settings = new Dictionary<string, string>(
            AntigravityManualCliConfiguration.CreateSettings(
                new AntigravityCliExecutableCheck(
                    AntigravityCliRejection.None,
                    AntigravityManualProviderTests.ExecutablePath,
                    ObservedVersion: "9.9.9",
                    AntigravityManualProviderTests.Digest)),
            StringComparer.Ordinal);
        if (includeLegacyVersion)
        {
            settings[AntigravityManualCliConfiguration.ExecutableVersionKey] = "1.5.27";
        }

        return new AccountConfiguration
        {
            AccountId = account.AccountId.Value,
            ProviderId = account.ProviderId.Value,
            Alias = account.Alias,
            Enabled = true,
            ProviderSettings = settings,
            BindingKeyId = Guid.NewGuid(),
            BindingFingerprint = "fingerprint",
            AuthorizationKind = QuotaAuthorizationKind.DelegatedProviderLogin,
        };
    }

    private static AntigravityManualCliComposition CreateComposition(
        FakeExecutableProbe probe,
        FakeProcessPreflight preflight,
        FakeCliRunner runner) =>
        new(
            new ManualClock(AntigravityManualProviderTests.Start),
            probe,
            preflight,
            runner);

    internal QuotaAccount Account { get; }

    internal AccountConfiguration Configuration { get; }

    internal FakeExecutableProbe Probe { get; } = new();

    internal FakeProcessPreflight Preflight { get; } = new();

    internal FakeCliRunner Runner { get; } = new();

    internal IQuotaProvider Provider { get; }

    public void Dispose()
    {
    }

    private sealed class ManualClock : TimeProvider
    {
        private readonly DateTimeOffset _now;

        internal ManualClock(DateTimeOffset now) => _now = now;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}

internal sealed class FakeExecutableProbe : IAntigravityCliExecutableProbe
{
    internal string CanonicalPath { get; set; } = AntigravityManualProviderTests.ExecutablePath;

    internal string? Version { get; set; } = "9.9.9";

    internal string Digest { get; set; } = AntigravityManualProviderTests.Digest;

    internal AntigravityCliRejection Rejection { get; set; }

    internal int Inspections { get; private set; }

    public AntigravityCliExecutableCheck Inspect(string executablePath)
    {
        Inspections++;
        return InspectCore(executablePath);
    }

    private AntigravityCliExecutableCheck InspectCore(string executablePath) =>
        Rejection == AntigravityCliRejection.None &&
        string.Equals(executablePath, CanonicalPath, StringComparison.OrdinalIgnoreCase)
            ? new AntigravityCliExecutableCheck(
                AntigravityCliRejection.None,
                CanonicalPath,
                Version,
                Digest)
            : new AntigravityCliExecutableCheck(
                Rejection == AntigravityCliRejection.None
                    ? AntigravityCliRejection.PathInvalid
                    : Rejection,
                null,
                null,
                null);
}

internal sealed class FakeProcessPreflight : IAntigravityProcessPreflight
{
    internal AntigravityProcessPreflightOutcome Outcome { get; set; } =
        AntigravityProcessPreflightOutcome.Clear;

    internal AntigravityProcessPreflightOutcome? NextOutcome { get; set; }

    internal Action? AfterInspect { get; set; }

    internal string? InspectedPath { get; private set; }

    public AntigravityProcessPreflightOutcome Inspect(string executablePath)
    {
        InspectedPath = executablePath;
        var outcome = NextOutcome ?? Outcome;
        NextOutcome = null;
        AfterInspect?.Invoke();
        return outcome;
    }
}

internal sealed class FakeCliRunner : IAntigravityCliRunner
{
    internal int Calls { get; private set; }

    internal string? ExecutablePath { get; private set; }

    internal AntigravityCliRunOutcome Outcome { get; set; } = AntigravityCliRunOutcome.Success;

    internal ReadOnlyMemory<byte> Output { get; set; } = ReadOnlyMemory<byte>.Empty;

    internal bool ContainmentUnverified { get; set; }

    public Task<AntigravityCliRunResult> RunAsync(
        string executablePath,
        CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        Calls++;
        ExecutablePath = executablePath;
        return Task.FromResult(new AntigravityCliRunResult(Outcome, Output)
        {
            ContainmentUnverified = ContainmentUnverified,
        });
    }
}
