using System.Globalization;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class QuotaMeterTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ConsumedPercentIsTheMeter()
    {
        var window = Window(
            "weekly",
            "Weekly",
            QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent,
            23m,
            unit: null,
            Start.AddHours(1));

        var view = QuotaWindowView.From(window, Start);

        AssertMeter(view, 23d);
        Assert.False(view.IsHistorical);
        Assert.Equal(PresentationTone.Healthy, view.Tone);
        Assert.Equal(string.Empty, view.MeterStatusText);
        Assert.False(view.HasMeterStatus);
        Assert.Equal(
            string.Create(CultureInfo.CurrentCulture, $"Weekly, {23:0.#}% used"),
            view.MeterAccessibleName);
    }

    [Fact]
    public void RemainingPercentIsShownAsUsed()
    {
        var window = Window(
            "weekly",
            "Weekly",
            QuotaWindowDirection.Remaining,
            QuotaWindowValueKind.Percent,
            77m,
            unit: null,
            Start.AddHours(1));

        var view = QuotaWindowView.From(window, Start);

        AssertMeter(view, 23d);
        Assert.Equal("23% used", view.ValueText);
        Assert.StartsWith("Weekly. 23% used. resets", view.AccessibleName, StringComparison.Ordinal);
        Assert.Equal(PresentationTone.Healthy, view.Tone);
        Assert.False(view.HasMeterStatus);
    }

    [Theory]
    [InlineData(QuotaWindowDirection.Remaining, 0)]
    [InlineData(QuotaWindowDirection.Consumed, 100)]
    public void FullyUsedIsAvailableAndCritical(
        QuotaWindowDirection direction,
        int value)
    {
        var window = Window(
            "weekly",
            "Weekly",
            direction,
            QuotaWindowValueKind.Percent,
            value,
            unit: null,
            Start.AddHours(1));

        var view = QuotaWindowView.From(window, Start);

        AssertMeter(view, 100d);
        Assert.Equal(PresentationTone.Critical, view.Tone);
        Assert.Equal("Exhausted", view.MeterStatusText);
        Assert.True(view.HasMeterStatus);
        Assert.Equal(
            string.Create(CultureInfo.CurrentCulture, $"Weekly, {100:0.#}% used"),
            view.MeterAccessibleName);
    }

    [Fact]
    public void AlmostUsedUpIsCautionUntilExhausted()
    {
        var low = QuotaWindowView.From(
            Window(
                "weekly",
                "Weekly",
                QuotaWindowDirection.Remaining,
                QuotaWindowValueKind.Percent,
                10m,
                unit: null,
                Start.AddHours(1)),
            Start);
        var healthy = QuotaWindowView.From(
            Window(
                "weekly",
                "Weekly",
                QuotaWindowDirection.Consumed,
                QuotaWindowValueKind.Percent,
                89.9m,
                unit: null,
                Start.AddHours(1)),
            Start);

        AssertMeter(low, 90d);
        Assert.Equal(PresentationTone.Caution, low.Tone);
        Assert.Equal("Almost used up", low.MeterStatusText);
        Assert.True(low.HasMeterStatus);

        AssertMeter(healthy, 89.9d);
        Assert.Equal(PresentationTone.Healthy, healthy.Tone);
        Assert.Equal(string.Empty, healthy.MeterStatusText);
    }

    [Fact]
    public void AmountOnlyWindowHasNoMeterAndNormalTone()
    {
        var window = Window(
            "requests",
            "Requests",
            QuotaWindowDirection.Remaining,
            QuotaWindowValueKind.Amount,
            42m,
            unit: "requests",
            Start.AddHours(1));

        var view = QuotaWindowView.From(window, Start);

        Assert.False(view.HasMeter);
        Assert.Null(view.MeterPercent);
        Assert.Equal(PresentationTone.Normal, view.Tone);
        Assert.Equal(string.Empty, view.MeterStatusText);
        Assert.False(view.HasMeterStatus);
        Assert.Equal(string.Empty, view.MeterAccessibleName);
    }

    [Fact]
    public void ExpiredWindowIsStaleWithoutMeter()
    {
        var window = Window(
            "weekly",
            "Weekly",
            QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent,
            23m,
            unit: null,
            Start);

        var view = QuotaWindowView.From(window, Start);

        Assert.True(view.IsExpired);
        Assert.False(view.HasMeter);
        Assert.Null(view.MeterPercent);
        Assert.Equal(PresentationTone.Stale, view.Tone);
        Assert.Equal("Expired", view.MeterStatusText);
        Assert.True(view.HasMeterStatus);
        Assert.Equal(string.Empty, view.MeterAccessibleName);
    }

    [Fact]
    public void MissingResetTimeIsExplicitAndDoesNotBlockFreshMeter()
    {
        var window = Window(
            "weekly",
            "Weekly",
            QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent,
            23m,
            unit: null,
            resetsAt: null);

        var view = QuotaWindowView.From(window, Start);

        Assert.False(view.IsExpired);
        Assert.Equal("Reset time unavailable", view.ResetText);
        AssertMeter(view, 23d);
        Assert.Equal(PresentationTone.Healthy, view.Tone);
    }

    [Fact]
    public void HistoricalViewHidesMeterAndUsesStaleTone()
    {
        var window = Window(
            "weekly",
            "Weekly",
            QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent,
            23m,
            unit: null,
            Start.AddHours(1));

        var view = QuotaWindowView.From(window, Start, allowCurrentMeter: false);

        Assert.True(view.IsHistorical);
        Assert.False(view.HasMeter);
        Assert.Null(view.MeterPercent);
        Assert.Equal(PresentationTone.Stale, view.Tone);
        Assert.Equal("Historical", view.MeterStatusText);
        Assert.True(view.HasMeterStatus);
        Assert.Equal(string.Empty, view.MeterAccessibleName);
    }

    [Fact]
    public void UnknownDirectionDoesNotProduceAMeter()
    {
        var window = Window(
            "weekly",
            "Weekly",
            (QuotaWindowDirection)99,
            QuotaWindowValueKind.Percent,
            23m,
            unit: null,
            Start.AddHours(1));

        var view = QuotaWindowView.From(window, Start);

        Assert.False(view.HasMeter);
        Assert.Null(view.MeterPercent);
        Assert.Equal("Used amount unavailable", view.ValueText);
        Assert.DoesNotContain("23", view.AccessibleName.Split(". resets")[0], StringComparison.Ordinal);
        Assert.Equal(PresentationTone.Normal, view.Tone);
        Assert.Equal(string.Empty, view.MeterStatusText);
    }

    [Fact]
    public void AnyRemainderIsNotExhausted()
    {
        var window = Window(
            "weekly",
            "Weekly",
            QuotaWindowDirection.Remaining,
            QuotaWindowValueKind.Percent,
            0.000000000000001m,
            unit: null,
            Start.AddHours(1));

        var view = QuotaWindowView.From(window, Start);

        Assert.Equal(PresentationTone.Caution, view.Tone);
        Assert.Equal("Almost used up", view.MeterStatusText);
    }

    [Theory]
    [InlineData(QuotaRefreshStatus.Ready, false, true, false, false, true)]
    [InlineData(QuotaRefreshStatus.Stale, true, true, false, false, false)]
    [InlineData(QuotaRefreshStatus.Ready, false, false, false, false, false)]
    [InlineData(QuotaRefreshStatus.Refreshing, false, true, false, false, false)]
    [InlineData(QuotaRefreshStatus.TransientFailure, false, true, false, true, false)]
    [InlineData(QuotaRefreshStatus.Ready, false, true, true, false, false)]
    [InlineData(QuotaRefreshStatus.AccountMismatch, false, true, false, true, false)]
    [InlineData(QuotaRefreshStatus.Conflict, false, true, false, true, false)]
    [InlineData(QuotaRefreshStatus.Ready, false, true, false, true, false)]
    public void CurrentMetersAreShownOnlyForReadyEnabledCurrentObservations(
        QuotaRefreshStatus status,
        bool isStale,
        bool isEnabled,
        bool isSuspended,
        bool hasFailure,
        bool expectMeter)
    {
        var viewModel = PopupFor(status, isStale, isEnabled, isSuspended, hasFailure);

        var window = Assert.Single(viewModel.Windows);
        if (expectMeter)
        {
            Assert.False(viewModel.HasHistoricalWindows);
            Assert.False(window.IsHistorical);
            AssertMeter(window, 23d);
            Assert.Equal(PresentationTone.Healthy, window.Tone);
            Assert.Equal(string.Empty, window.MeterStatusText);
        }
        else
        {
            Assert.True(viewModel.HasHistoricalWindows);
            Assert.True(window.IsHistorical);
            Assert.False(window.HasMeter);
            Assert.Null(window.MeterPercent);
            Assert.Equal(PresentationTone.Stale, window.Tone);
            Assert.Equal("Historical", window.MeterStatusText);
        }
    }

    private static QuotaPopupViewModel PopupFor(
        QuotaRefreshStatus status,
        bool isStale,
        bool isEnabled,
        bool isSuspended,
        bool hasFailure)
    {
        var viewModel = new QuotaPopupViewModel(new ManualTimeProvider(Start));
        var observation = Observation(
            Window(
                "weekly",
                "Weekly",
                QuotaWindowDirection.Consumed,
                QuotaWindowValueKind.Percent,
                23m,
                unit: null,
                Start.AddHours(1)));
        var state = new QuotaAccountState
        {
            Account = observation.Account,
            Observation = observation,
            Failure = hasFailure ? new QuotaReadFailure(QuotaFailureKind.Transient) : null,
            Status = status,
            IsStale = isStale,
            IsSuspended = isSuspended,
            CanRequestManualRefresh = !isSuspended,
        };

        viewModel.Update(state, isEnabled);
        return viewModel;
    }

    private static void AssertMeter(QuotaWindowView view, double expected)
    {
        Assert.True(view.HasMeter);
        Assert.True(view.MeterPercent.HasValue);
        Assert.Equal(expected, view.MeterPercent.Value);
    }

    private static QuotaWindow Window(
        string key,
        string label,
        QuotaWindowDirection direction,
        QuotaWindowValueKind valueKind,
        decimal value,
        string? unit,
        DateTimeOffset? resetsAt) =>
        new(key, label, direction, valueKind, value, unit, resetsAt, TimeSpan.FromDays(7));

    private static QuotaObservation Observation(QuotaWindow window) =>
        new(
            new QuotaAccount(
                QuotaAccountId.New(),
                new ProviderId("fake"),
                "Work account",
                QuotaAuthorizationKind.DelegatedProviderLogin),
            new QuotaSource("Fake provider", "1.0", QuotaDeliveryMode.OnDemand),
            Start,
            Start,
            new[] { window },
            bankedResets: null,
            planLabel: "Plus",
            QuotaObservationTimeBasis.ProviderSource);
}
