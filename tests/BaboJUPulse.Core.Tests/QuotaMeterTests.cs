using System.Globalization;
using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.Presentation.SharedUi.SharedVisuals;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class QuotaMeterTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(QuotaWindowDirection.Remaining, 0)]
    [InlineData(QuotaWindowDirection.Consumed, 100)]
    public void FullyUsedIsAvailableAndCritical(QuotaWindowDirection direction, int value)
    {
        var row = RowFor(PercentWindow(value, direction));

        AssertMeter(row, 100d, "100%");
        Assert.Equal(PresentationTone.Critical, row.SecondaryTone);
        Assert.Contains("Weekly: 100% used", row.TooltipText, StringComparison.Ordinal);
    }

    [Fact]
    public void ZeroUsedHasAMeterButNoReportedWindowHasNone()
    {
        var zero = RowFor(PercentWindow(0m));
        AssertMeter(zero, 0d, "0%");
        Assert.Contains("Weekly: 0% used", zero.TooltipText, StringComparison.Ordinal);

        var empty = RowFor();
        AssertNoMeter(empty);
        Assert.Equal("Current", empty.StatusText);
        Assert.DoesNotContain("% used", empty.TooltipText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(QuotaWindowDirection.Consumed, "Requests: 42 requests used")]
    [InlineData(QuotaWindowDirection.Remaining, "Requests: Used amount unavailable")]
    public void AnAmountNeverBecomesAPercentage(QuotaWindowDirection direction, string expected)
    {
        var row = RowFor(new QuotaWindow(
            "requests",
            "Requests",
            direction,
            QuotaWindowValueKind.Amount,
            42m,
            "requests",
            Start.AddHours(1),
            TimeSpan.FromDays(7)));

        AssertNoMeter(row);
        Assert.Contains(expected, row.TooltipText, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingResetTimeIsExplicitAndDoesNotBlockTheMeter()
    {
        var row = RowFor(PercentWindow(23m, resetsAt: null));

        AssertMeter(row, 23d, "23%");
        Assert.Equal("Weekly: 23% used · Reset time unavailable", row.TooltipText);
    }

    [Fact]
    public void AWindowIsExpiredExactlyAtItsResetTime()
    {
        var row = RowFor(PercentWindow(23m, resetsAt: Start));

        AssertNoMeter(row);
        Assert.Equal("Expired", row.SecondaryPercentText);
        Assert.Contains(
            string.Create(CultureInfo.CurrentCulture, $"Weekly: Expired · Reset time passed ({Start.ToLocalTime():g})"),
            row.TooltipText,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TheTooltipKeepsTheFractionThatTheMeterTextRounds()
    {
        var row = RowFor(PercentWindow(10.1m, QuotaWindowDirection.Remaining));

        AssertMeter(row, 89.9d, "90%");
        Assert.Contains(
            string.Create(CultureInfo.CurrentCulture, $"Weekly: {89.9m:0.#}% used"),
            row.TooltipText,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("99.499999999999999", 0.5d, "0%", PresentationTone.Normal, "0.5")]
    [InlineData("99.9", 0.09999999999999432d, "0%", PresentationTone.Normal, "0.1")]
    [InlineData("15.0000000000000072", 85d, "85%", PresentationTone.Critical, "85")]
    public void ARemainingReadingIsConvertedBeforeItIsSubtracted(
        string remaining,
        double expected,
        string expectedText,
        PresentationTone expectedTone,
        string expectedTooltipUsed)
    {
        var row = RowFor(PercentWindow(
            decimal.Parse(remaining, CultureInfo.InvariantCulture),
            QuotaWindowDirection.Remaining));

        Assert.Equal(expected, row.SecondaryUsedPercent);
        Assert.Equal(expectedText, row.SecondaryPercentText);
        Assert.Equal(expectedTone, row.SecondaryTone);
        var tooltipUsed = decimal.Parse(expectedTooltipUsed, CultureInfo.InvariantCulture);
        Assert.Contains(
            string.Create(CultureInfo.CurrentCulture, $"Weekly: {tooltipUsed:0.#}% used"),
            row.TooltipText,
            StringComparison.Ordinal);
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
        var state = StateWith(PercentWindow(23m)) with
        {
            Failure = hasFailure ? new QuotaReadFailure(QuotaFailureKind.Transient) : null,
            Status = status,
            IsStale = isStale,
            IsSuspended = isSuspended,
            CanRequestManualRefresh = !isSuspended,
        };

        var row = RowFor(state, isEnabled);

        Assert.Contains("Weekly: 23% used", row.TooltipText, StringComparison.Ordinal);
        if (expectMeter)
        {
            AssertMeter(row, 23d, "23%");
        }
        else
        {
            AssertNoMeter(row);
            Assert.Equal("—", row.SecondaryPercentText);
            Assert.Equal(PresentationTone.Stale, row.SecondaryTone);
        }
    }

    private static void AssertMeter(AccountListItemViewModel row, double expected, string expectedText)
    {
        Assert.True(row.ShowTwinMeters);
        Assert.True(row.HasSecondaryMeter);
        Assert.True(row.SecondaryUsedPercent.HasValue);
        Assert.Equal(expected, row.SecondaryUsedPercent.Value, precision: 6);
        Assert.Equal(expectedText, row.SecondaryPercentText);
    }

    private static void AssertNoMeter(AccountListItemViewModel row)
    {
        Assert.False(row.ShowTwinMeters);
        Assert.False(row.HasPrimaryMeter);
        Assert.False(row.HasSecondaryMeter);
    }

    private static AccountListItemViewModel RowFor(params QuotaWindow[] windows) =>
        RowFor(StateWith(windows), isEnabled: true);

    private static AccountListItemViewModel RowFor(QuotaAccountState state, bool isEnabled)
    {
        var row = TestProviders.Row(state.Account.AccountId, Start);
        row.Update(state, isEnabled);
        return row;
    }

    private static QuotaWindow PercentWindow(
        decimal value,
        QuotaWindowDirection direction = QuotaWindowDirection.Consumed) =>
        PercentWindow(value, Start.AddHours(1), direction);

    private static QuotaWindow PercentWindow(
        decimal value,
        DateTimeOffset? resetsAt,
        QuotaWindowDirection direction = QuotaWindowDirection.Consumed) =>
        new(
            "weekly",
            "Weekly",
            direction,
            QuotaWindowValueKind.Percent,
            value,
            unit: null,
            resetsAt,
            TimeSpan.FromDays(7));

    private static QuotaAccountState StateWith(params QuotaWindow[] windows)
    {
        var account = new QuotaAccount(
            QuotaAccountId.New(),
            new ProviderId("fake"),
            "Work account",
            QuotaAuthorizationKind.DelegatedProviderLogin);
        return new QuotaAccountState
        {
            Account = account,
            Status = QuotaRefreshStatus.Ready,
            CanRequestManualRefresh = true,
            Observation = new QuotaObservation(
                account,
                new QuotaSource("Fake provider", "1.0", QuotaDeliveryMode.OnDemand),
                Start,
                Start,
                windows,
                bankedResets: null,
                planLabel: "Plus",
                QuotaObservationTimeBasis.ProviderSource),
        };
    }
}
