using BaboJUPulse.Core.Providers.Antigravity;
using BaboJUPulse.Core.Providers.Shared.PassiveCapture;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AntigravityEnrollmentTests
{
    [Fact]
    public async Task EnrollmentRequiresConsentAValidIntendedEmailAndNoExtraSettings()
    {
        using var fixture = new AntigravityCompositionFixture();

        var noConsent = await fixture.Composition.EnrollAsync(
            AntigravityTestEnrollmentRequests.Create(consent: false),
            CancellationToken.None);
        var noEmail = await fixture.Composition.EnrollAsync(
            new AccountEnrollmentRequest(
                "Antigravity",
                consentGranted: true,
                new Dictionary<string, string>(StringComparer.Ordinal)),
            CancellationToken.None);
        var invalidEmail = await fixture.Composition.EnrollAsync(
            AntigravityTestEnrollmentRequests.Create(email: "not-an-email"),
            CancellationToken.None);
        var extraSetting = await fixture.Composition.EnrollAsync(
            new AccountEnrollmentRequest(
                "Antigravity",
                consentGranted: true,
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    [AntigravityProviderComposition.IntendedEmailKey] = "developer@example.com",
                    ["other"] = "value",
                }),
            CancellationToken.None);

        Assert.False(noConsent.IsSuccess);
        Assert.False(noEmail.IsSuccess);
        Assert.False(invalidEmail.IsSuccess);
        Assert.False(extraSetting.IsSuccess);
    }

    [Fact]
    public async Task EnrollmentSettingsAreOpaqueAndCreateTheMarker()
    {
        using var fixture = new AntigravityCompositionFixture();

        var result = await fixture.Composition.EnrollAsync(
            AntigravityTestEnrollmentRequests.Create(),
            CancellationToken.None);
        var enrollment = Assert.IsType<QuotaEnrollment>(result.Enrollment);
        var settings = enrollment.ProviderSettings;

        Assert.Equal(4, settings.Count);
        Assert.DoesNotContain(
            settings.Values,
            value => value.Contains("developer@example.com", StringComparison.OrdinalIgnoreCase));
        Assert.True(AntigravityIdentityMarker.TryDecodeSalt(
            settings[AntigravityProviderComposition.IdentitySaltKey],
            out _));
        Assert.True(AntigravityIdentityMarker.IsValidMarker(
            settings[AntigravityProviderComposition.IdentityMarkerKey]));

        Assert.True(await fixture.Composition.CreateLocalStateAsync(
            settings,
            CancellationToken.None));
        var paths = PassiveCapturePaths.Create(
            fixture.CaptureRoot,
            Guid.ParseExact(settings[AntigravityProviderComposition.CaptureGenerationKey], "D"),
            PassiveCaptureLayout.Antigravity);
        Assert.True(File.Exists(paths.MarkerPath));
        Assert.False(File.Exists(paths.SnapshotPath));
    }

    [Fact]
    public async Task PersistedConfigurationDoesNotContainRawEmailOrConversationIdentifier()
    {
        using var fixture = new AntigravityCompositionFixture();
        var enrollment = await fixture.EnrollAsync();
        var configuration = await fixture.LoadConfigurationAsync();
        Assert.True(enrollment.IsSuccess);
        Assert.NotNull(configuration);

        await fixture.WriteAsync(configuration);
        var configurationText = await File.ReadAllTextAsync(fixture.ConfigurationPath);

        Assert.DoesNotContain(
            "developer@example.com",
            configurationText,
            StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(
            "shared-conversation",
            configurationText,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task RemovalUsesTheGenerationWhenComparisonMaterialIsCorrupt()
    {
        using var fixture = new AntigravityCompositionFixture();
        var result = await fixture.Composition.EnrollAsync(
            AntigravityTestEnrollmentRequests.Create(),
            CancellationToken.None);
        var settings = Assert.IsType<QuotaEnrollment>(result.Enrollment).ProviderSettings;
        Assert.True(await fixture.Composition.CreateLocalStateAsync(
            settings,
            CancellationToken.None));
        var corrupt = new Dictionary<string, string>(settings, StringComparer.Ordinal);
        corrupt.Remove(AntigravityProviderComposition.IdentitySaltKey);
        corrupt.Remove(AntigravityProviderComposition.IdentityMarkerKey);

        Assert.True(await fixture.Composition.RemoveLocalStateAsync(
            corrupt,
            CancellationToken.None));
        Assert.False(Directory.EnumerateDirectories(fixture.CaptureRoot).Any());
    }

    [Fact]
    public async Task RemovalWithoutGenerationIsExplicitWhenOwnedStateMayRemain()
    {
        using var fixture = new AntigravityCompositionFixture();
        var orphan = Path.Combine(fixture.CaptureRoot, Guid.NewGuid().ToString("D"));
        Directory.CreateDirectory(orphan);

        Assert.False(await fixture.Composition.RemoveLocalStateAsync(
            new Dictionary<string, string>(StringComparer.Ordinal),
            CancellationToken.None));
        Assert.True(Directory.Exists(orphan));
    }

    [Fact]
    public async Task RemovalWithoutGenerationReportsIncompleteEvenWhenNoOwnedStateExists()
    {
        using var fixture = new AntigravityCompositionFixture();

        Assert.False(await fixture.Composition.RemoveLocalStateAsync(
            new Dictionary<string, string>(StringComparer.Ordinal),
            CancellationToken.None));
    }

    [Fact]
    public async Task RemovalWithoutGenerationRetainsUnrelatedDirectoriesAndReportsIncomplete()
    {
        using var fixture = new AntigravityCompositionFixture();
        var unrelated = Path.Combine(fixture.CaptureRoot, "notes");
        Directory.CreateDirectory(unrelated);

        Assert.False(await fixture.Composition.RemoveLocalStateAsync(
            new Dictionary<string, string>(StringComparer.Ordinal),
            CancellationToken.None));
        Assert.True(Directory.Exists(unrelated));
    }

    [Fact]
    public async Task RemovalDeletesOnlyTheOwnedGenerationDirectory()
    {
        using var fixture = new AntigravityCompositionFixture();
        var result = await fixture.Composition.EnrollAsync(
            AntigravityTestEnrollmentRequests.Create(),
            CancellationToken.None);
        var settings = Assert.IsType<QuotaEnrollment>(result.Enrollment).ProviderSettings;
        Assert.True(await fixture.Composition.CreateLocalStateAsync(
            settings,
            CancellationToken.None));
        var unrelated = Path.Combine(fixture.CaptureRoot, "unrelated.txt");
        await File.WriteAllTextAsync(unrelated, "keep");

        Assert.True(await fixture.Composition.RemoveLocalStateAsync(
            settings,
            CancellationToken.None));

        Assert.True(File.Exists(unrelated));
        Assert.False(Directory.EnumerateDirectories(fixture.CaptureRoot).Any());
    }
}
