using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Antigravity;

namespace BaboJUPulse.Core.Tests;

public sealed class AntigravityManualEnrollmentTests
{
    [Fact]
    public async Task ExplicitNativeExecutableEnrollsAsUnverifiedManualSource()
    {
        using var fixture = new ManualEnrollmentFixture();
        var result = await fixture.Composition.EnrollAsync(
            ManualRequest(consent: true),
            CancellationToken.None);

        var enrollment = result.Enrollment;
        Assert.NotNull(enrollment);
        Assert.Equal(QuotaAuthorizationKind.DelegatedProviderLogin, enrollment.AuthorizationKind);
        Assert.Equal(QuotaDeliveryMode.OnDemand, enrollment.Source.DeliveryMode);
        Assert.Equal(
            AntigravityManualCliConfiguration.ManualMode,
            enrollment.ProviderSettings[AntigravityManualCliConfiguration.AcquisitionModeKey]);
        Assert.Equal(
            AntigravityManualProviderTests.Digest,
            enrollment.ProviderSettings[AntigravityManualCliConfiguration.ExecutableSha256Key]);
        Assert.True(enrollment.ProviderSettings.ContainsKey(
            AntigravityProviderComposition.CaptureGenerationKey));
        Assert.True(enrollment.ProviderSettings.ContainsKey(
            AntigravityProviderComposition.CaptureContextKey));
        Assert.True(await fixture.Composition.CreateLocalStateAsync(
            enrollment.ProviderSettings,
            CancellationToken.None));
        Assert.False(Directory.Exists(fixture.CaptureRoot));
        Assert.True(await fixture.Composition.RemoveLocalStateAsync(
            enrollment.ProviderSettings,
            CancellationToken.None));
    }

    [Fact]
    public async Task ManualEnrollmentRequiresConsentAndSupportedNativeVersion()
    {
        using var fixture = new ManualEnrollmentFixture();
        Assert.Null((await fixture.Composition.EnrollAsync(
            ManualRequest(consent: false),
            CancellationToken.None)).Enrollment);

        fixture.Probe.Version = "1.5.24";
        Assert.Null((await fixture.Composition.EnrollAsync(
            ManualRequest(consent: true),
            CancellationToken.None)).Enrollment);
    }

    [Theory]
    [InlineData(@"C:\Antigravity\agy.cmd")]
    [InlineData(@"C:\Antigravity\agy.bat")]
    public async Task ScriptAndShimTargetsAreRejectedWithoutInspection(string path)
    {
        using var fixture = new ManualEnrollmentFixture();
        var request = new AccountEnrollmentRequest(
            "Manual",
            true,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [AntigravityManualCliConfiguration.AcquisitionModeKey] =
                    AntigravityManualCliConfiguration.ManualMode,
                [AntigravityManualCliConfiguration.ExecutablePathKey] = path,
            });

        Assert.Null((await fixture.Composition.EnrollAsync(
            request,
            CancellationToken.None)).Enrollment);
        Assert.Equal(0, fixture.Probe.Inspections);
    }

    [Fact]
    public void ManualAndLegacyPassiveCapabilitiesDiffer()
    {
        using var fixture = new ManualEnrollmentFixture();
        var manual = new AccountConfiguration
        {
            AccountId = Guid.NewGuid(),
            ProviderId = "antigravity",
            Alias = "Manual",
            Enabled = true,
            ProviderSettings = ManualSettings(),
            BindingKeyId = Guid.NewGuid(),
            BindingFingerprint = "fingerprint",
            AuthorizationKind = QuotaAuthorizationKind.DelegatedProviderLogin,
        };
        var passive = manual with
        {
            ProviderSettings = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [AntigravityProviderComposition.CaptureGenerationKey] = Guid.NewGuid().ToString("D"),
            },
            AuthorizationKind = QuotaAuthorizationKind.LocalCapture,
        };

        Assert.Equal(
            QuotaRefreshCapability.ExplicitManual,
            fixture.Composition.GetRefreshCapability(manual));
        Assert.Equal(
            QuotaRefreshCapability.Automatic,
            fixture.Composition.GetRefreshCapability(passive));
    }

    [Fact]
    public async Task LegacyPassiveEnrollmentKeepsItsCaptureBehavior()
    {
        using var fixture = new ManualEnrollmentFixture();
        var request = new AccountEnrollmentRequest(
            "Legacy",
            true,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [AntigravityProviderComposition.IntendedEmailKey] = "developer@example.com",
            });

        var enrollment = (await fixture.Composition.EnrollAsync(
            request,
            CancellationToken.None)).Enrollment;

        Assert.NotNull(enrollment);
        Assert.Equal(QuotaAuthorizationKind.LocalCapture, enrollment.AuthorizationKind);
        Assert.Equal(QuotaDeliveryMode.Passive, enrollment.Source.DeliveryMode);
        Assert.True(await fixture.Composition.CreateLocalStateAsync(
            enrollment.ProviderSettings,
            CancellationToken.None));
        Assert.True(Directory.Exists(fixture.CaptureRoot));
    }

    private static AccountEnrollmentRequest ManualRequest(bool consent) =>
        new(
            "Manual",
            consent,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [AntigravityManualCliConfiguration.AcquisitionModeKey] =
                    AntigravityManualCliConfiguration.ManualMode,
                [AntigravityManualCliConfiguration.ExecutablePathKey] =
                    AntigravityManualProviderTests.ExecutablePath,
            });

    private static IReadOnlyDictionary<string, string> ManualSettings() =>
        AntigravityManualCliConfiguration.CreateSettings(
            new AntigravityCliExecutableCheck(
                AntigravityCliRejection.None,
                AntigravityManualProviderTests.ExecutablePath,
                AntigravityManualCliConfiguration.SupportedVersion,
                AntigravityManualProviderTests.Digest));
}

internal sealed class ManualEnrollmentFixture : IDisposable
{
    private readonly string _root;

    internal ManualEnrollmentFixture()
    {
        _root = Path.Combine(Path.GetTempPath(), "bju-antigravity-" + Guid.NewGuid().ToString("N"));
        CaptureRoot = Path.Combine(_root, "capture");
        Composition = new AntigravityProviderComposition(
            new ManualTimeProvider(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero)),
            CaptureRoot,
            Probe,
            new FakeProcessPreflight(),
            new FakeCliRunner());
    }

    internal string CaptureRoot { get; }

    internal FakeExecutableProbe Probe { get; } = new();

    internal AntigravityProviderComposition Composition { get; }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
