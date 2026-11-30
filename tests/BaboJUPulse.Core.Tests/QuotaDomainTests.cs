using System.Security.Cryptography;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class QuotaDomainTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ConsumedPercentageExposesOnlyAnExplicitDerivedRemainder()
    {
        var window = new QuotaWindow(
            "codex:primary",
            "Codex primary",
            QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent,
            25m,
            unit: null,
            Start.AddHours(1),
            TimeSpan.FromHours(5));

        Assert.True(window.TryGetDerivedRemainingPercent(out var remaining));
        Assert.Equal(75m, remaining);
        Assert.Equal(TimeSpan.Zero, window.ResetsAt?.Offset);
    }

    [Fact]
    public void AmountWindowHasNoDerivedPercentageOrImplicitUnit()
    {
        var window = new QuotaWindow(
            "other:bucket",
            "Other",
            QuotaWindowDirection.Remaining,
            QuotaWindowValueKind.Amount,
            42m,
            "requests",
            resetsAt: null,
            duration: null);

        Assert.False(window.TryGetDerivedRemainingPercent(out _));
        Assert.Equal("requests", window.Unit);
        Assert.Throws<ArgumentException>(() => new QuotaWindow(
            "invalid",
            null,
            QuotaWindowDirection.Remaining,
            QuotaWindowValueKind.Amount,
            1m,
            unit: null,
            resetsAt: null,
            duration: null));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void InvalidPercentageIsRejected(int value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new QuotaWindow(
            "invalid",
            null,
            QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent,
            value,
            unit: null,
            resetsAt: null,
            duration: null));
    }

    [Fact]
    public void ObservationRejectsDuplicateWindowKeysAndPreservesZeroBankedResets()
    {
        var account = Account();
        var source = new QuotaSource("Fake", "1", QuotaDeliveryMode.OnDemand);
        var first = Window("same");
        var second = Window("same");

        Assert.Throws<ArgumentException>(() => new QuotaObservation(
            account,
            source,
            Start,
            Start,
            new[] { first, second },
            new BankedResets(0, null),
            planLabel: null));

        var observation = new QuotaObservation(
            account,
            source,
            Start,
            Start,
            new[] { first },
            new BankedResets(0, null),
            planLabel: "Plan");
        Assert.Equal(0, observation.BankedResets?.AvailableCount);
        Assert.Null(new QuotaObservation(
            account,
            source,
            Start,
            Start,
            Array.Empty<QuotaWindow>(),
            bankedResets: null,
            planLabel: null).BankedResets);
    }

    [Fact]
    public void BindingFingerprintIsKeyedStableAndRedactsMaterial()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var otherKey = RandomNumberGenerator.GetBytes(32);
        var material = QuotaBindingMaterial.FromStableParts("codex.chatgpt", "user-1", "account-1");

        var fingerprint = QuotaBindingFingerprint.Create(key, material);

        Assert.True(QuotaBindingFingerprint.Matches(key, material, fingerprint));
        Assert.False(QuotaBindingFingerprint.Matches(otherKey, material, fingerprint));
        Assert.False(QuotaBindingFingerprint.Matches(key, QuotaBindingMaterial.FromStableParts("codex.chatgpt", "user-2", "account-1"), fingerprint));
        Assert.Equal("[binding material]", material.ToString());
        Assert.DoesNotContain("user-1", material.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void BindingMaterialEncodingCannotCollideAcrossPartBoundaries()
    {
        var first = QuotaBindingMaterial.FromStableParts("a", "bc");
        var second = QuotaBindingMaterial.FromStableParts("ab", "c");
        var key = RandomNumberGenerator.GetBytes(32);

        Assert.NotEqual(
            QuotaBindingFingerprint.Create(key, first),
            QuotaBindingFingerprint.Create(key, second));
    }

    [Fact]
    public void TransientBackoffIsCappedAndRetryAfterWins()
    {
        var policy = new QuotaRefreshPolicy(
            interval: TimeSpan.FromMinutes(10),
            staleAfter: TimeSpan.FromMinutes(30),
            transientBackoffBase: TimeSpan.FromMinutes(1),
            transientBackoffCap: TimeSpan.FromMinutes(5),
            jitterFraction: 0);

        Assert.Equal(TimeSpan.FromMinutes(1), policy.TransientDelay(1, null));
        Assert.Equal(TimeSpan.FromMinutes(2), policy.TransientDelay(2, null));
        Assert.Equal(TimeSpan.FromMinutes(4), policy.TransientDelay(3, null));
        Assert.Equal(TimeSpan.FromMinutes(5), policy.TransientDelay(10, null));
        Assert.Equal(TimeSpan.FromMinutes(8), policy.TransientDelay(1, TimeSpan.FromMinutes(8)));
        Assert.Equal(TimeSpan.FromMinutes(10), policy.WithJitter(TimeSpan.FromMinutes(10), 0.5));

        var jittered = new QuotaRefreshPolicy(jitterFraction: 0.2);
        Assert.True(jittered.WithJitter(TimeSpan.FromMinutes(10), 0) < TimeSpan.FromMinutes(10));
        Assert.True(jittered.WithJitter(TimeSpan.FromMinutes(10), 0.999) > TimeSpan.FromMinutes(10));
    }

    private static QuotaAccount Account() =>
        new(QuotaAccountId.New(), new ProviderId("fake"), "Alias", QuotaAuthorizationKind.DelegatedProviderLogin);

    private static QuotaWindow Window(string key) =>
        new(
            key,
            null,
            QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent,
            10m,
            unit: null,
            resetsAt: null,
            duration: null);
}
