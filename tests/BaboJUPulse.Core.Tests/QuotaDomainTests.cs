using System.Globalization;
using System.Security.Cryptography;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class QuotaDomainTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(QuotaWindowDirection.Consumed, "23.375", "23.375", "76.625")]
    [InlineData(QuotaWindowDirection.Remaining, "23.375", "76.625", "23.375")]
    [InlineData(QuotaWindowDirection.Consumed, "0", "0", "100")]
    [InlineData(QuotaWindowDirection.Remaining, "0", "100", "0")]
    public void APercentageReadsAsUsedAndRemainingInEitherDirection(
        QuotaWindowDirection direction,
        string reported,
        string used,
        string remaining)
    {
        var window = PercentWindow(direction, Parse(reported));

        Assert.Equal(Parse(used), window.UsedPercent);
        Assert.Equal(Parse(remaining), window.RemainingPercent);
        Assert.Equal(direction, window.Direction);
        Assert.Equal(Parse(reported), window.Value);
    }

    [Theory]
    [InlineData(QuotaWindowDirection.Consumed)]
    [InlineData(QuotaWindowDirection.Remaining)]
    public void AmountWindowHasNoPercentageOrImplicitUnit(QuotaWindowDirection direction)
    {
        var window = AmountWindow(direction, "requests");

        Assert.Null(window.UsedPercent);
        Assert.Null(window.RemainingPercent);
        Assert.Equal("requests", window.Unit);
        Assert.Throws<ArgumentException>(() => AmountWindow(direction, unit: null));
    }

    [Fact]
    public void AnUndeclaredDirectionOrValueKindIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            "direction",
            () => PercentWindow((QuotaWindowDirection)99, 23m));
        Assert.Throws<ArgumentOutOfRangeException>(
            "direction",
            () => AmountWindow((QuotaWindowDirection)99, "requests"));
        Assert.Throws<ArgumentOutOfRangeException>(
            "valueKind",
            () => AmountWindow(QuotaWindowDirection.Consumed, "requests", (QuotaWindowValueKind)99));
    }

    [Fact]
    public void AWindowExpiresAtItsResetInstantAndKeepsItsReading()
    {
        var reset = Start.AddHours(1);
        var window = PercentWindow(QuotaWindowDirection.Consumed, 25m, reset.ToOffset(TimeSpan.FromHours(9)));

        Assert.Equal(TimeSpan.Zero, window.ResetsAt?.Offset);
        Assert.False(window.IsExpiredAt(reset.AddTicks(-1)));
        Assert.True(window.IsExpiredAt(reset.ToOffset(TimeSpan.FromHours(-5))));
        Assert.True(window.IsExpiredAt(reset.AddTicks(1)));
        Assert.Equal(25m, window.UsedPercent);
        Assert.False(PercentWindow(QuotaWindowDirection.Consumed, 25m).IsExpiredAt(DateTimeOffset.MaxValue));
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

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void BindingMaterialRejectsAnEmptyPart(string empty) =>
        Assert.Throws<ArgumentException>(() => QuotaBindingMaterial.FromStableParts("codex.chatgpt", empty, "account-1"));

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

    private static decimal Parse(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);

    private static QuotaWindow PercentWindow(
        QuotaWindowDirection direction,
        decimal value,
        DateTimeOffset? resetsAt = null) =>
        new("weekly", "Weekly", direction, QuotaWindowValueKind.Percent, value, unit: null, resetsAt, duration: null);

    private static QuotaWindow AmountWindow(
        QuotaWindowDirection direction,
        string? unit,
        QuotaWindowValueKind valueKind = QuotaWindowValueKind.Amount) =>
        new("requests", "Requests", direction, valueKind, 42m, unit, resetsAt: null, duration: null);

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
