using System.Security.Cryptography;
using BaboJUPulse.Core.Providers.ClaudeCode;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeProviderTests : IDisposable
{
    private readonly ClaudeCodeProviderFixture _fixture = new();

    [Fact]
    public async Task EnrollmentReadsOnceAndStoresOnlyTheFolder()
    {
        var enrollment = await _fixture.EnrollAsync();

        Assert.Equal(1, _fixture.Child.Starts);
        Assert.Equal(QuotaAuthorizationKind.DelegatedProviderLogin, enrollment.AuthorizationKind);
        Assert.Equal(QuotaDeliveryMode.OnDemand, enrollment.Source.DeliveryMode);
        var setting = Assert.Single(enrollment.ProviderSettings);
        Assert.Equal(ClaudeCodeProviderComposition.ConfigDirectoryKey, setting.Key);
        Assert.Equal(_fixture.Child.Folder, setting.Value);
    }

    [Theory]
    [InlineData("empty", QuotaFailureKind.NoSubscriptionQuota)]
    [InlineData("no-plan", QuotaFailureKind.NoSubscriptionQuota)]
    [InlineData("signed-out", QuotaFailureKind.AuthRequired)]
    [InlineData("changed", QuotaFailureKind.Malformed)]
    [InlineData("exit", QuotaFailureKind.Transient)]
    public async Task EnrollmentNeedsAReportedLimit(string mode, QuotaFailureKind expected)
    {
        _fixture.Child.SetMode(mode);

        var result = await ClaudeCodeProviderFixture.CreateComposition().EnrollAsync(_fixture.Request(), CancellationToken.None);

        Assert.Equal(expected, result.Failure?.Kind);
    }

    [Fact]
    public async Task EnrollmentWithoutConsentOrProgramStartsNothing()
    {
        var refused = await ClaudeCodeProviderFixture.CreateComposition().EnrollAsync(
            _fixture.Request(consentGranted: false),
            CancellationToken.None);
        var missing = await ClaudeCodeProviderFixture.CreateComposition(static () => null).EnrollAsync(_fixture.Request(), CancellationToken.None);

        Assert.Equal(QuotaFailureKind.Unsupported, refused.Failure?.Kind);
        Assert.Equal(QuotaFailureKind.Unsupported, missing.Failure?.Kind);
        Assert.Equal(0, _fixture.Child.Starts);
    }

    [Fact]
    public async Task ReadReportsTheLimitsWithTheTimeOfTheRead()
    {
        var configuration = _fixture.Configuration(await _fixture.EnrollAsync());

        var result = await ClaudeCodeProviderFixture.ReadAsync(configuration, _fixture.Key);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Observation);
        Assert.NotEmpty(result.Observation.Windows);
        Assert.Equal(QuotaObservationTimeBasis.AcquisitionFallback, result.Observation.TimeBasis);
        Assert.Equal(ClaudeCodeProviderFixture.Start, result.Observation.AcquiredAt);
        Assert.Null(result.Observation.PlanLabel);
        Assert.Equal(2, _fixture.Child.Starts);
    }

    [Fact]
    public async Task ReadStopsBeforeTheProgramWhenTheFolderIsNotTheBoundOne()
    {
        var configuration = _fixture.Configuration(await _fixture.EnrollAsync());

        var otherKey = await ClaudeCodeProviderFixture.ReadAsync(configuration, RandomNumberGenerator.GetBytes(32));
        using var other = new ClaudeCodeTestChild();
        var otherFolder = await ClaudeCodeProviderFixture.ReadAsync(
            configuration with { ProviderSettings = ClaudeCodeProviderFixture.Settings(other.Folder) },
            _fixture.Key);
        var missingFolder = await ClaudeCodeProviderFixture.ReadAsync(
            configuration with { ProviderSettings = ClaudeCodeProviderFixture.Settings(Path.Combine(_fixture.Child.Folder, "missing")) },
            _fixture.Key);

        Assert.Equal(QuotaFailureKind.AccountMismatch, otherKey.Failure?.Kind);
        Assert.Equal(QuotaFailureKind.AccountMismatch, otherFolder.Failure?.Kind);
        Assert.Equal(QuotaFailureKind.ContextUnavailable, missingFolder.Failure?.Kind);
        Assert.Equal(1, _fixture.Child.Starts);
        Assert.Equal(0, other.Starts);
    }

    [Fact]
    public async Task AnAccountFromAnEarlierReleaseHasNoReader()
    {
        var configuration = _fixture.Configuration(await _fixture.EnrollAsync()) with
        {
            AuthorizationKind = QuotaAuthorizationKind.LocalCapture,
        };

        using var verifier = new HmacQuotaBindingVerifier(_fixture.Key, configuration.BindingFingerprint);
        Assert.Throws<ArgumentException>(() => ClaudeCodeProviderFixture.CreateComposition().CreateProvider(configuration, verifier));
    }

    public void Dispose() => _fixture.Dispose();
}
